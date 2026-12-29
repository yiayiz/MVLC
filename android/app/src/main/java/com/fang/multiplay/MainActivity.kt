package com.fang.multiplay

import android.Manifest
import android.content.Intent
import android.content.pm.ActivityInfo
import android.content.pm.PackageManager
import android.content.res.ColorStateList
import android.content.res.Configuration
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.provider.OpenableColumns
import android.text.InputType
import android.view.View
import android.view.ViewGroup
import android.widget.CheckBox
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.PopupMenu
import android.widget.RadioButton
import android.widget.RadioGroup
import android.widget.ScrollView
import android.widget.Toast
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.GridLayoutManager
import androidx.recyclerview.widget.LinearLayoutManager
import com.fang.multiplay.data.AppLock
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.MediaEntry
import com.fang.multiplay.data.MetaStore
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.ServerConfig
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.SourceType
import com.fang.multiplay.data.UrlStore
import com.fang.multiplay.databinding.ActivityMainBinding
import com.fang.multiplay.source.HttpClients
import com.fang.multiplay.source.LocalBrowser
import com.fang.multiplay.source.M3uParser
import com.fang.multiplay.source.SmbSessionManager
import com.fang.multiplay.source.VideoFiles
import com.fang.multiplay.source.WebDavClient
import com.fang.multiplay.ui.EntryAdapter
import com.fang.multiplay.ui.ThumbLoader
import com.fang.multiplay.ui.dp
import com.fang.multiplay.ui.setVisible
import com.google.android.material.chip.Chip
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import okhttp3.Request
import java.io.IOException

class MainActivity : AppCompatActivity() {

    private sealed class Tab {
        object Local : Tab()
        object Favorites : Tab()
        object Recent : Tab()
        object Url : Tab()
        data class Server(val config: ServerConfig) : Tab()
    }

    private lateinit var binding: ActivityMainBinding
    private lateinit var adapter: EntryAdapter
    private val selected = LinkedHashMap<String, PlayItem>()
    private val webDavClients = HashMap<String, WebDavClient>()
    private var rawEntries: List<MediaEntry> = emptyList()
    private var entries: MutableList<MediaEntry> = ArrayList()
    private var currentTab: Tab = Tab.Local
    private var currentPath: String = ""
    private var searchQuery: String = ""
    private var lastEmptyText: String? = null
    private var favGroupFilter: String? = null
    private var loadJob: Job? = null
    private var locked = false
    private var backgroundAt = 0L
    private var lockDialog: AlertDialog? = null

    private val permissionLauncher = registerForActivityResult(ActivityResultContracts.RequestPermission()) { granted ->
        if (granted) {
            loadCurrent()
        } else {
            Toast.makeText(this, "需要授予媒体权限才能读取本地视频", Toast.LENGTH_LONG).show()
        }
    }

    private val pickFilesLauncher = registerForActivityResult(ActivityResultContracts.OpenMultipleDocuments()) { uris ->
        if (uris.isNullOrEmpty()) return@registerForActivityResult
        var added = 0
        for (uri in uris) {
            try {
                contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
            } catch (_: Exception) {
            }
            val name = queryDisplayName(uri) ?: uri.lastPathSegment ?: "文件"
            val item = PlayItem(
                title = name,
                uri = uri,
                isHls = VideoFiles.isHls(name),
                isDash = VideoFiles.isDash(name)
            )
            selected[uri.toString()] = item
            added++
        }
        adapter.setSelected(selected.keys)
        updateBottomBar()
        Toast.makeText(this, "已选择 $added 个文件，点右下角「播放」", Toast.LENGTH_SHORT).show()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityMainBinding.inflate(layoutInflater)
        setContentView(binding.root)
        applySystemBars()

        ViewCompat.setOnApplyWindowInsetsListener(binding.root) { v, insets ->
            val bars = insets.getInsets(
                WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout()
            )
            v.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            insets
        }

        adapter = EntryAdapter(
            onClick = { onEntryClick(it) },
            onLongClick = { onEntryLongClick(it) },
            onFavoriteClick = { onFavoriteClick(it) }
        )
        binding.recycler.adapter = adapter
        binding.recycler.itemAnimator = null
        binding.recycler.setHasFixedSize(true)
        applyViewMode()

        binding.btnAdd.setOnClickListener { showAddMenu() }
        binding.btnSettings.setOnClickListener { startActivity(Intent(this, SettingsActivity::class.java)) }
        binding.btnSearch.setOnClickListener { showSearchDialog() }
        binding.btnUp.setOnClickListener { goUp() }
        binding.btnSelectAll.setOnClickListener { selectAllVisible() }
        binding.btnClear.setOnClickListener { clearSelection() }
        binding.btnPlay.setOnClickListener { playSelected() }
        binding.btnViewMode.setOnClickListener { toggleViewMode() }
        binding.btnSort.setOnClickListener { showSortMenu() }

        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                if (currentTab is Tab.Server && currentPath.isNotEmpty()) {
                    goUp()
                } else {
                    isEnabled = false
                    onBackPressedDispatcher.onBackPressed()
                }
            }
        })

        locked = Settings.appLockEnabled && AppLock.isSet()
        refreshChips()
        loadCurrent()
        updateBottomBar()
    }

    private fun applySystemBars() {
        val dark = (resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES
        val controller = WindowInsetsControllerCompat(window, window.decorView)
        controller.isAppearanceLightStatusBars = !dark
        controller.isAppearanceLightNavigationBars = !dark
    }

    // ================= 视图模式 / 排序 =================

    private fun gridSpanCount(): Int {
        val w = resources.configuration.screenWidthDp
        return when {
            w >= 840 -> 4
            w >= 600 -> 3
            else -> 2
        }
    }

    private fun applyViewMode() {
        val grid = Settings.viewMode == Settings.VIEW_GRID
        adapter.setViewMode(grid)
        binding.recycler.layoutManager = if (grid) GridLayoutManager(this, gridSpanCount()) else LinearLayoutManager(this)
        binding.btnViewMode.setImageResource(if (grid) R.drawable.ic_view_list else R.drawable.ic_view_grid)
    }

    private fun toggleViewMode() {
        Settings.viewMode = if (Settings.viewMode == Settings.VIEW_GRID) Settings.VIEW_LIST else Settings.VIEW_GRID
        applyViewMode()
    }

    private fun showSortMenu() {
        val options = listOf(
            Settings.SORT_NAME_ASC to "名称 A → Z",
            Settings.SORT_NAME_DESC to "名称 Z → A",
            Settings.SORT_DATE_DESC to "修改时间（新 → 旧）",
            Settings.SORT_DATE_ASC to "修改时间（旧 → 新）",
            Settings.SORT_SIZE_DESC to "大小（大 → 小）",
            Settings.SORT_SIZE_ASC to "大小（小 → 大）"
        )
        val popup = PopupMenu(this, binding.btnSort)
        options.forEachIndexed { i, (mode, label) ->
            popup.menu.add(0, i, i, if (Settings.sortMode == mode) "✓ $label" else label)
        }
        popup.menu.add(0, 100, 100, "刷新")
        popup.setOnMenuItemClickListener { mi ->
            if (mi.itemId == 100) {
                loadCurrent()
                return@setOnMenuItemClickListener true
            }
            Settings.sortMode = options[mi.itemId].first
            applyFilterAndSort()
            true
        }
        popup.show()
    }

    private fun sortEntries(list: List<MediaEntry>): List<MediaEntry> {
        val folders = list.filter { it.isDirectory }.sortedWith(compareBy(String.CASE_INSENSITIVE_ORDER) { it.name })
        val files = list.filter { !it.isDirectory }
        val cmp: Comparator<MediaEntry> = when (Settings.sortMode) {
            Settings.SORT_NAME_DESC -> compareByDescending(String.CASE_INSENSITIVE_ORDER) { it.name }
            Settings.SORT_DATE_DESC -> compareByDescending<MediaEntry> { it.lastModified }.thenBy(String.CASE_INSENSITIVE_ORDER) { it.name }
            Settings.SORT_DATE_ASC -> compareBy<MediaEntry> { it.lastModified }.thenBy(String.CASE_INSENSITIVE_ORDER) { it.name }
            Settings.SORT_SIZE_DESC -> compareByDescending<MediaEntry> { it.size }.thenBy(String.CASE_INSENSITIVE_ORDER) { it.name }
            Settings.SORT_SIZE_ASC -> compareBy<MediaEntry> { it.size }.thenBy(String.CASE_INSENSITIVE_ORDER) { it.name }
            else -> compareBy(String.CASE_INSENSITIVE_ORDER) { it.name }
        }
        return folders + files.sortedWith(cmp)
    }

    private fun applyFilterAndSort() {
        val filtered = if (searchQuery.isEmpty()) rawEntries else rawEntries.filter { it.name.contains(searchQuery, true) }
        entries = sortEntries(filtered).toMutableList()
        adapter.submit(entries, selected.keys, favoriteKeys())
        val empty = when {
            entries.isNotEmpty() -> null
            searchQuery.isNotEmpty() && rawEntries.isNotEmpty() -> "没有匹配「$searchQuery」的视频"
            rawEntries.isEmpty() -> lastEmptyText
            else -> null
        }
        binding.tvEmpty.text = empty ?: ""
        binding.tvEmpty.setVisible(entries.isEmpty() && !empty.isNullOrEmpty())
        binding.recycler.setVisible(entries.isNotEmpty())
        updatePathBar()
    }

    // ================= 标签页 =================

    private fun refreshChips() {
        binding.chipGroup.removeAllViews()
        val tabs = ArrayList<Pair<String, Tab>>()
        tabs.add("本地" to Tab.Local)
        tabs.add("收藏" to Tab.Favorites)
        tabs.add("最近" to Tab.Recent)
        tabs.add("网络" to Tab.Url)
        ServerStore.all().forEach { cfg ->
            tabs.add(cfg.name.ifEmpty { cfg.host } to Tab.Server(cfg))
        }
        var checkedChip: Chip? = null
        tabs.forEach { (label, tab) ->
            val chip = Chip(this)
            chip.id = View.generateViewId()
            chip.text = label
            chip.isCheckable = true
            chip.isCheckedIconVisible = false
            chip.chipBackgroundColor = ColorStateList.valueOf(getColor(R.color.surface_high))
            chip.setTextColor(ColorStateList.valueOf(getColor(R.color.text_primary)))
            chip.chipStrokeColor = ColorStateList.valueOf(getColor(R.color.divider))
            chip.chipStrokeWidth = resources.displayMetrics.density
            chip.tag = tab
            chip.setOnLongClickListener {
                if (tab is Tab.Server) {
                    showServerActions(tab.config)
                    true
                } else {
                    false
                }
            }
            binding.chipGroup.addView(chip)
            if (tab == currentTab) checkedChip = chip
        }
        binding.chipGroup.setOnCheckedStateChangeListener { group, ids ->
            if (ids.isEmpty()) return@setOnCheckedStateChangeListener
            val chip = group.findViewById<Chip>(ids[0])
            val tab = chip?.tag as? Tab ?: return@setOnCheckedStateChangeListener
            if (tab != currentTab) selectTab(tab)
        }
        checkedChip?.isChecked = true
    }

    private fun selectTab(tab: Tab) {
        currentTab = tab
        currentPath = ""
        searchQuery = ""
        favGroupFilter = null
        refreshChips()
        loadCurrent()
    }

    private fun loadCurrent() {
        loadJob?.cancel()
        when (val tab = currentTab) {
            is Tab.Local -> loadLocal()
            is Tab.Favorites -> {
                val list = FavoriteStore.all(favGroupFilter).map { item ->
                    val key = item.uri.toString()
                    MediaEntry(
                        name = item.title,
                        path = key,
                        isDirectory = false,
                        sourceId = item.sourceId,
                        uri = item.uri,
                        isVideo = true,
                        durationMs = MetaStore.duration(key),
                        progressMs = MetaStore.position(key)
                    )
                }
                showEntries(list, if (list.isEmpty()) "还没有收藏，点视频上的星标即可收藏" else null)
            }
            is Tab.Recent -> {
                val list = ServerStore.recent().map { item ->
                    val key = item.uri.toString()
                    MediaEntry(
                        name = item.title,
                        path = key,
                        isDirectory = false,
                        sourceId = item.sourceId,
                        uri = item.uri,
                        isVideo = true,
                        durationMs = MetaStore.duration(key),
                        progressMs = MetaStore.position(key)
                    )
                }
                showEntries(list, if (list.isEmpty()) "暂无播放记录" else null)
            }
            is Tab.Url -> {
                val list = UrlStore.all().map { item ->
                    val key = item.uri.toString()
                    MediaEntry(
                        name = item.title,
                        path = key,
                        isDirectory = false,
                        sourceId = item.sourceId,
                        uri = item.uri,
                        isVideo = true,
                        durationMs = MetaStore.duration(key),
                        progressMs = MetaStore.position(key)
                    )
                }
                showEntries(list, if (list.isEmpty()) "还没有添加网络地址，点右上角 + 添加" else null)
            }
            is Tab.Server -> loadServer(tab.config)
        }
        updatePathBar()
    }

    private fun loadLocal() {
        if (!hasMediaPermission()) {
            showEntries(emptyList(), "需要授予媒体权限才能读取本地视频")
            requestMediaPermission()
            return
        }
        setLoading(true)
        loadJob = lifecycleScope.launch {
            val list = withContext(Dispatchers.IO) {
                runCatching { LocalBrowser.queryVideos(this@MainActivity) }.getOrElse {
                    AppLog.append("local", "query failed: ${it.message}")
                    emptyList()
                }
            }
            setLoading(false)
            val empty = if (list.isEmpty()) "没有找到本地视频，可点右上角 + 选择「系统文件选择」" else null
            showEntries(list, empty)
        }
    }

    private fun loadServer(config: ServerConfig) {
        setLoading(true)
        binding.tvEmpty.text = "加载中…"
        binding.tvEmpty.setVisible(true)
        loadJob = lifecycleScope.launch {
            val result = withContext(Dispatchers.IO) {
                runCatching { listServer(config, currentPath) }
            }
            setLoading(false)
            result.onSuccess { list ->
                showEntries(list, if (list.isEmpty()) "此文件夹为空" else null)
            }.onFailure { e ->
                AppLog.append("server", "list ${config.type} ${config.host} $currentPath failed: ${e.message}")
                showEntries(emptyList(), "加载失败：${e.message ?: e.javaClass.simpleName}")
            }
        }
    }

    private fun listServer(config: ServerConfig, path: String): List<MediaEntry> {
        return when (config.type) {
            SourceType.WEBDAV -> {
                val client = webDavClients.getOrPut(config.id) { WebDavClient(config) }
                client.list(path)
            }
            SourceType.SMB -> {
                if (config.share.isBlank()) throw IOException("请先长按服务器标签编辑，填写共享名（如 homes、public）")
                SmbSessionManager.get().list(config, config.share, path)
            }
            else -> emptyList()
        }
    }

    private fun showEntries(list: List<MediaEntry>, emptyText: String?) {
        rawEntries = list
        lastEmptyText = emptyText
        applyFilterAndSort()
    }

    private fun setLoading(loading: Boolean) {
        binding.progress.setVisible(loading)
        if (loading) binding.tvEmpty.setVisible(false)
    }

    private fun updatePathBar() {
        val tab = currentTab
        val searchSuffix = if (searchQuery.isNotEmpty()) " · 搜索：$searchQuery" else ""
        val pathText = when (tab) {
            is Tab.Local -> "本地视频$searchSuffix"
            is Tab.Favorites -> "我的收藏" + (favGroupFilter?.let { " / $it" } ?: "") + searchSuffix
            is Tab.Recent -> "最近播放$searchSuffix"
            is Tab.Url -> "网络地址$searchSuffix"
            is Tab.Server -> {
                val root = tab.config.name.ifEmpty { tab.config.host }
                val prefix = if (tab.config.type == SourceType.SMB) {
                    "$root / ${tab.config.share.ifEmpty { "?" }}"
                } else {
                    root
                }
                (if (currentPath.isEmpty()) prefix else "$prefix / ${currentPath.replace("/", " / ")}") + searchSuffix
            }
        }
        binding.tvPath.text = pathText
        binding.btnUp.alpha = if (tab is Tab.Server && currentPath.isNotEmpty()) 1f else 0.3f
        binding.btnSelectAll.setVisible(entries.any { !it.isDirectory })
        refreshFavGroupBar()
    }

    // ================= 收藏分组 =================

    private fun refreshFavGroupBar() {
        val show = currentTab is Tab.Favorites
        binding.favGroupScroll.setVisible(show)
        if (!show) return
        binding.favGroupBar.removeAllViews()
        val groups = FavoriteStore.groups()
        if (favGroupFilter != null && favGroupFilter !in groups) favGroupFilter = null
        val items = ArrayList<Pair<String, String?>>()
        items.add("全部 (${FavoriteStore.all().size})" to null)
        for (g in groups) items.add("$g (${FavoriteStore.count(g)})" to g)
        var checked: Chip? = null
        for ((label, filter) in items) {
            val chip = Chip(this).apply {
                text = label
                isCheckable = true
                isCheckedIconVisible = false
                chipBackgroundColor = ColorStateList.valueOf(getColor(R.color.surface_high))
                setTextColor(ColorStateList.valueOf(getColor(R.color.text_primary)))
                chipStrokeColor = ColorStateList.valueOf(getColor(R.color.divider))
                chipStrokeWidth = resources.displayMetrics.density
                setOnClickListener {
                    favGroupFilter = filter
                    refreshFavGroupBar()
                    loadCurrent()
                }
                setOnLongClickListener {
                    if (filter != null) {
                        showGroupActions(filter)
                        true
                    } else {
                        false
                    }
                }
            }
            binding.favGroupBar.addView(chip)
            if (filter == favGroupFilter) checked = chip
        }
        val addChip = Chip(this).apply {
            text = "＋ 分组"
            isCheckable = false
            chipBackgroundColor = ColorStateList.valueOf(getColor(R.color.surface_high))
            setTextColor(ColorStateList.valueOf(getColor(R.color.accent)))
            setOnClickListener { promptNewGroup() }
        }
        binding.favGroupBar.addView(addChip)
        checked?.isChecked = true
    }

    private fun promptNewGroup() {
        val et = editText("分组名称（如：电影、监控）", "", InputType.TYPE_CLASS_TEXT)
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
            addView(et)
        }
        AlertDialog.Builder(this)
            .setTitle("新建收藏分组")
            .setView(container)
            .setPositiveButton("创建") { _, _ ->
                val name = et.text.toString().trim()
                if (name.isEmpty()) return@setPositiveButton
                if (FavoriteStore.addGroup(name)) {
                    Toast.makeText(this, "已创建分组「$name」", Toast.LENGTH_SHORT).show()
                    refreshFavGroupBar()
                } else {
                    Toast.makeText(this, "分组已存在", Toast.LENGTH_SHORT).show()
                }
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun showGroupActions(group: String) {
        AlertDialog.Builder(this)
            .setTitle("分组：$group")
            .setItems(arrayOf("重命名", "删除分组（收藏项移到「${FavoriteStore.DEFAULT_GROUP}」）")) { _, which ->
                if (which == 0) {
                    val et = editText("新名称", group, InputType.TYPE_CLASS_TEXT)
                    val container = LinearLayout(this).apply {
                        setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
                        addView(et)
                    }
                    AlertDialog.Builder(this)
                        .setTitle("重命名分组")
                        .setView(container)
                        .setPositiveButton("确定") { _, _ ->
                            val newName = et.text.toString().trim()
                            if (FavoriteStore.renameGroup(group, newName)) {
                                if (favGroupFilter == group) favGroupFilter = newName
                                refreshFavGroupBar()
                                loadCurrent()
                            } else {
                                Toast.makeText(this, "名称无效或已存在", Toast.LENGTH_SHORT).show()
                            }
                        }
                        .setNegativeButton("取消", null)
                        .show()
                } else {
                    if (FavoriteStore.deleteGroup(group)) {
                        if (favGroupFilter == group) favGroupFilter = null
                        Toast.makeText(this, "已删除分组「$group」", Toast.LENGTH_SHORT).show()
                        refreshFavGroupBar()
                        loadCurrent()
                    }
                }
            }
            .show()
    }

    private fun moveToGroupDialog(item: PlayItem) {
        val groups = FavoriteStore.groups()
        val current = FavoriteStore.groupOf(item.uri.toString())
        val labels = groups.map { if (it == current) "✓ $it" else it }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("移动到分组")
            .setItems(labels) { _, which ->
                val target = groups[which]
                if (FavoriteStore.moveToGroup(item.uri.toString(), target)) {
                    Toast.makeText(this, "已移动到「$target」", Toast.LENGTH_SHORT).show()
                    loadCurrent()
                }
            }
            .setNegativeButton("取消", null)
            .show()
    }

    // ================= 导航 =================

    private fun goUp() {
        if (currentTab is Tab.Server && currentPath.isNotEmpty()) {
            currentPath = if (currentPath.contains('/')) currentPath.substringBeforeLast('/') else ""
            loadCurrent()
        }
    }

    private fun onEntryClick(entry: MediaEntry) {
        if (entry.isDirectory) {
            currentPath = entry.path
            loadCurrent()
            return
        }
        toggleSelect(entry)
    }

    private fun onEntryLongClick(entry: MediaEntry) {
        if (entry.isDirectory) return
        val uri = entry.uri ?: return
        val item = toPlayItem(entry)
        when (currentTab) {
            is Tab.Favorites -> {
                AlertDialog.Builder(this)
                    .setTitle(entry.name)
                    .setItems(arrayOf("立即播放", "移动到分组…", "取消收藏")) { _, which ->
                        when (which) {
                            0 -> startPlayer(listOf(item))
                            1 -> moveToGroupDialog(item)
                            else -> {
                                FavoriteStore.remove(uri.toString())
                                loadCurrent()
                            }
                        }
                    }
                    .show()
            }
            is Tab.Recent -> {
                AlertDialog.Builder(this)
                    .setTitle(entry.name)
                    .setItems(arrayOf("立即播放", "从最近记录移除")) { _, which ->
                        if (which == 0) startPlayer(listOf(item))
                        else {
                            ServerStore.removeRecent(uri.toString())
                            loadCurrent()
                        }
                    }
                    .show()
            }
            is Tab.Url -> {
                AlertDialog.Builder(this)
                    .setTitle(entry.name)
                    .setItems(arrayOf("立即播放", "删除该地址")) { _, which ->
                        if (which == 0) startPlayer(listOf(item))
                        else {
                            UrlStore.remove(uri.toString())
                            selected.remove(uri.toString())
                            updateBottomBar()
                            loadCurrent()
                        }
                    }
                    .show()
            }
            else -> startPlayer(listOf(item))
        }
    }

    private fun toPlayItem(entry: MediaEntry): PlayItem {
        val uri = entry.uri ?: Uri.parse("")
        return PlayItem(
            title = entry.name,
            uri = uri,
            sourceId = entry.sourceId,
            isHls = VideoFiles.isHls(entry.name),
            isDash = VideoFiles.isDash(entry.name),
            trustAllCerts = ServerStore.get(entry.sourceId)?.trustAllCerts ?: false
        )
    }

    private fun favoriteKeys(): Set<String> = FavoriteStore.all().map { it.uri.toString() }.toSet()

    private fun onFavoriteClick(entry: MediaEntry) {
        val uri = entry.uri ?: return
        val item = toPlayItem(entry)
        val fav = FavoriteStore.toggle(item)
        Toast.makeText(this, if (fav) "已收藏" else "已取消收藏", Toast.LENGTH_SHORT).show()
        if (currentTab is Tab.Favorites) {
            loadCurrent()
        } else {
            adapter.setFavorites(favoriteKeys())
        }
    }

    private fun applyOrientation() {
        requestedOrientation = when (Settings.orientation) {
            Settings.ORIENT_PORTRAIT -> ActivityInfo.SCREEN_ORIENTATION_PORTRAIT
            Settings.ORIENT_LANDSCAPE -> ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
            else -> ActivityInfo.SCREEN_ORIENTATION_SENSOR
        }
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        applyViewMode()
        applySystemBars()
    }

    override fun onResume() {
        super.onResume()
        applyOrientation()
        applySystemBars()
        val app = application as App
        if (Settings.appLockEnabled && AppLock.isSet()) {
            val away = if (app.backgroundAt > 0) app.foregroundAt - app.backgroundAt else 0L
            if (locked || (app.backgroundAt > 0 && away > Settings.lockTimeoutSec * 1000L)) {
                locked = true
                showLockDialog()
            }
        }
        app.backgroundAt = 0
        if (::adapter.isInitialized) {
            adapter.setFavorites(favoriteKeys())
            adapter.notifyDataSetChanged()
        }
    }

    // ================= 应用锁 =================

    private fun showLockDialog() {
        if (lockDialog?.isShowing == true) return
        val et = editText("输入 4 位密码", "", InputType.TYPE_CLASS_NUMBER or InputType.TYPE_NUMBER_VARIATION_PASSWORD)
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(12f), dp(20f), dp(4f))
            addView(et)
        }
        val dialog = AlertDialog.Builder(this)
            .setTitle("应用已锁定")
            .setView(container)
            .setCancelable(false)
            .setPositiveButton("解锁", null)
            .setNegativeButton("退出", null)
            .create()
        dialog.setOnShowListener {
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                val pin = et.text.toString().trim()
                if (AppLock.verify(pin)) {
                    locked = false
                    dialog.dismiss()
                } else {
                    et.setText("")
                    Toast.makeText(this, "密码错误", Toast.LENGTH_SHORT).show()
                }
            }
            dialog.getButton(AlertDialog.BUTTON_NEGATIVE).setOnClickListener {
                dialog.dismiss()
                finishAffinity()
            }
        }
        lockDialog = dialog
        dialog.show()
    }

    // ================= 选择 / 播放 =================

    private fun toggleSelect(entry: MediaEntry) {
        val uri = entry.uri ?: return
        val key = uri.toString()
        if (selected.containsKey(key)) {
            selected.remove(key)
        } else {
            selected[key] = toPlayItem(entry)
        }
        adapter.setSelected(selected.keys)
        updateBottomBar()
    }

    private fun selectAllVisible() {
        val videos = entries.filter { !it.isDirectory && it.uri != null }
        if (videos.isEmpty()) return
        val allSelected = videos.all { selected.containsKey(it.uri.toString()) }
        if (allSelected) {
            videos.forEach { selected.remove(it.uri.toString()) }
        } else {
            videos.forEach { e ->
                val uri = e.uri ?: return@forEach
                selected[uri.toString()] = toPlayItem(e)
            }
        }
        adapter.setSelected(selected.keys)
        updateBottomBar()
    }

    private fun clearSelection() {
        selected.clear()
        adapter.setSelected(selected.keys)
        updateBottomBar()
    }

    private fun updateBottomBar() {
        binding.tvSelected.text = "已选 ${selected.size} 个"
        binding.btnPlay.isEnabled = selected.isNotEmpty()
        binding.btnPlay.alpha = if (selected.isNotEmpty()) 1f else 0.5f
        binding.btnClear.setVisible(selected.isNotEmpty())
    }

    private fun playSelected() {
        val items = selected.values.toList()
        if (items.isEmpty()) {
            Toast.makeText(this, "请先选择视频", Toast.LENGTH_SHORT).show()
            return
        }
        if (items.size > 9) {
            Toast.makeText(this, "最多同时播放 9 个，已取前 9 个", Toast.LENGTH_SHORT).show()
        }
        startPlayer(items.take(9))
    }

    private fun startPlayer(items: List<PlayItem>) {
        val intent = Intent(this, PlayerActivity::class.java)
        intent.putExtra(PlayerActivity.EXTRA_ITEMS, PlayItem.listToJson(items))
        startActivity(intent)
    }

    // ================= 添加 / 服务器 =================

    private fun showAddMenu() {
        val popup = PopupMenu(this, binding.btnAdd)
        popup.menu.add(0, 0, 0, "添加 WebDAV 服务器")
        popup.menu.add(0, 1, 1, "添加 SMB 服务器")
        popup.menu.add(0, 2, 2, "添加网络地址 / m3u8")
        popup.menu.add(0, 3, 3, "系统文件选择（本地 / 存储卡）")
        popup.setOnMenuItemClickListener { mi ->
            when (mi.itemId) {
                0 -> showServerDialog(null, SourceType.WEBDAV)
                1 -> showServerDialog(null, SourceType.SMB)
                2 -> showUrlDialog()
                3 -> pickFilesLauncher.launch(arrayOf("*/*"))
            }
            true
        }
        popup.show()
    }

    private fun showServerActions(config: ServerConfig) {
        AlertDialog.Builder(this)
            .setTitle(config.name.ifEmpty { config.host })
            .setItems(arrayOf("编辑", "删除")) { _, which ->
                if (which == 0) showServerDialog(config, config.type) else confirmDeleteServer(config)
            }
            .show()
    }

    private fun confirmDeleteServer(config: ServerConfig) {
        AlertDialog.Builder(this)
            .setTitle("删除服务器")
            .setMessage("确定删除「${config.name.ifEmpty { config.host }}」吗？")
            .setPositiveButton("删除") { _, _ ->
                ServerStore.delete(config.id)
                webDavClients.remove(config.id)
                SmbSessionManager.get().closeServer(config.id)
                if (currentTab == Tab.Server(config)) selectTab(Tab.Local) else refreshChips()
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun showServerDialog(existing: ServerConfig?, initialType: SourceType) {
        val container = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
        }
        var type = existing?.type ?: initialType

        val rg = RadioGroup(this)
        rg.orientation = RadioGroup.HORIZONTAL
        val rbWebdav = RadioButton(this).apply {
            text = "WebDAV"
            id = View.generateViewId()
        }
        val rbSmb = RadioButton(this).apply {
            text = "SMB / Samba"
            id = View.generateViewId()
        }
        rg.addView(rbWebdav)
        rg.addView(rbSmb)
        if (type == SourceType.WEBDAV) rbWebdav.isChecked = true else rbSmb.isChecked = true
        if (existing == null) container.addView(rg)

        val etName = editText("名称（如：家里的 NAS）", existing?.name ?: "", InputType.TYPE_CLASS_TEXT)
        val etHost = editText("主机 / IP（如 192.168.1.10）", existing?.host ?: "", InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI)
        val etPort = editText("端口", (existing?.port ?: if (type == SourceType.WEBDAV) 80 else 445).toString(), InputType.TYPE_CLASS_NUMBER)
        val etBase = editText("路径（WebDAV，如 /dav 或 /remote.php/dav/files/用户名）", existing?.basePath ?: "", InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI)
        val etShare = editText("共享名（SMB，如 homes、public、video）", existing?.share ?: "", InputType.TYPE_CLASS_TEXT)
        val etUser = editText("用户名", existing?.username ?: "", InputType.TYPE_CLASS_TEXT)
        val etPass = editText("密码", existing?.password ?: "", InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_PASSWORD)
        val etDomain = editText("域（SMB，可留空）", existing?.domain ?: "", InputType.TYPE_CLASS_TEXT)
        val cbHttps = CheckBox(this).apply {
            text = "使用 HTTPS"
            isChecked = existing?.useHttps ?: false
        }
        val cbTrust = CheckBox(this).apply {
            text = "忽略 HTTPS 证书校验（自签名证书）"
            isChecked = existing?.trustAllCerts ?: false
        }
        cbHttps.setOnCheckedChangeListener { _, checked ->
            val cur = etPort.text.toString().toIntOrNull()
            if (checked && cur == 80) etPort.setText("443")
            else if (!checked && cur == 443) etPort.setText("80")
        }

        container.addView(etName)
        container.addView(etHost)
        container.addView(etPort)
        container.addView(etBase)
        container.addView(cbHttps)
        container.addView(cbTrust)
        container.addView(etShare)
        container.addView(etDomain)
        container.addView(etUser)
        container.addView(etPass)

        fun applyTypeUi() {
            val webdav = type == SourceType.WEBDAV
            etBase.setVisible(webdav)
            cbHttps.setVisible(webdav)
            cbTrust.setVisible(webdav)
            etShare.setVisible(!webdav)
            etDomain.setVisible(!webdav)
            if (existing == null) {
                val cur = etPort.text.toString().toIntOrNull()
                if (cur == null || cur == 80 || cur == 443 || cur == 445) {
                    etPort.setText(if (webdav) "80" else "445")
                }
            }
        }
        applyTypeUi()
        rg.setOnCheckedChangeListener { _, checkedId ->
            type = if (checkedId == rbSmb.id) SourceType.SMB else SourceType.WEBDAV
            applyTypeUi()
        }

        val scroll = ScrollView(this).apply { addView(container) }

        fun buildConfig(): ServerConfig? {
            val host = etHost.text.toString().trim()
            if (host.isEmpty()) {
                Toast.makeText(this, "请填写主机 / IP", Toast.LENGTH_SHORT).show()
                return null
            }
            val defaultPort = if (type == SourceType.WEBDAV) {
                if (cbHttps.isChecked) 443 else 80
            } else {
                445
            }
            val port = etPort.text.toString().trim().toIntOrNull() ?: defaultPort
            val name = etName.text.toString().trim().ifEmpty { host }
            return ServerConfig(
                id = existing?.id ?: ServerStore.newId(),
                type = type,
                name = name,
                host = host,
                port = port,
                username = etUser.text.toString().trim(),
                password = etPass.text.toString(),
                share = etShare.text.toString().trim().trim('/'),
                basePath = etBase.text.toString().trim(),
                useHttps = cbHttps.isChecked,
                trustAllCerts = cbTrust.isChecked,
                domain = etDomain.text.toString().trim()
            )
        }

        val dialog = AlertDialog.Builder(this)
            .setTitle(if (existing == null) "添加服务器" else "编辑服务器")
            .setView(scroll)
            .setPositiveButton("保存", null)
            .setNeutralButton("测试连接", null)
            .setNegativeButton("取消", null)
            .create()
        dialog.setOnShowListener {
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                val cfg = buildConfig() ?: return@setOnClickListener
                ServerStore.save(cfg)
                webDavClients.remove(cfg.id)
                if (cfg.type == SourceType.SMB) SmbSessionManager.get().closeServer(cfg.id)
                dialog.dismiss()
                selectTab(Tab.Server(cfg))
            }
            dialog.getButton(AlertDialog.BUTTON_NEUTRAL).setOnClickListener {
                val cfg = buildConfig() ?: return@setOnClickListener
                val btn = dialog.getButton(AlertDialog.BUTTON_NEUTRAL)
                btn.isEnabled = false
                btn.text = "正在连接…"
                lifecycleScope.launch {
                    val res = withContext(Dispatchers.IO) { runCatching { listServer(cfg, "") } }
                    btn.isEnabled = true
                    btn.text = "测试连接"
                    res.onSuccess {
                        Toast.makeText(this@MainActivity, "连接成功，根目录有 ${it.size} 项", Toast.LENGTH_LONG).show()
                    }.onFailure {
                        Toast.makeText(this@MainActivity, "连接失败：${it.message ?: it.javaClass.simpleName}", Toast.LENGTH_LONG).show()
                    }
                }
            }
        }
        dialog.show()
    }

    private fun showUrlDialog() {
        val container = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
        }
        val etUrl = editText("地址（http/https，支持 .m3u8 / .mpd / .m3u）", "", InputType.TYPE_CLASS_TEXT or InputType.TYPE_TEXT_VARIATION_URI)
        val etName = editText("名称（可留空）", "", InputType.TYPE_CLASS_TEXT)
        container.addView(etUrl)
        container.addView(etName)
        val dialog = AlertDialog.Builder(this)
            .setTitle("添加网络地址")
            .setView(container)
            .setPositiveButton("添加", null)
            .setNegativeButton("取消", null)
            .create()
        dialog.setOnShowListener {
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener {
                val raw = etUrl.text.toString().trim()
                if (raw.isEmpty()) {
                    Toast.makeText(this, "请输入地址", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                val url = if (raw.contains("://")) raw else "http://$raw"
                val uri = Uri.parse(url)
                if (uri.scheme != "http" && uri.scheme != "https") {
                    Toast.makeText(this, "仅支持 http/https 地址", Toast.LENGTH_SHORT).show()
                    return@setOnClickListener
                }
                val name = etName.text.toString().trim().ifEmpty { uri.lastPathSegment ?: url }
                dialog.dismiss()
                if (url.endsWith(".m3u", true) && !url.endsWith(".m3u8", true)) {
                    fetchM3u(url)
                } else {
                    val item = PlayItem(
                        title = name,
                        uri = uri,
                        isHls = VideoFiles.isHls(url),
                        isDash = VideoFiles.isDash(url)
                    )
                    UrlStore.add(item)
                    selected[uri.toString()] = item
                    selectTab(Tab.Url)
                    updateBottomBar()
                    Toast.makeText(this, "已添加", Toast.LENGTH_SHORT).show()
                }
            }
        }
        dialog.show()
    }

    private fun fetchM3u(url: String) {
        setLoading(true)
        lifecycleScope.launch {
            val res = withContext(Dispatchers.IO) {
                runCatching {
                    val client = HttpClients.forUrl(false)
                    val req = Request.Builder().url(url).build()
                    client.newCall(req).execute().use { resp ->
                        if (!resp.isSuccessful) throw IOException("HTTP ${resp.code}")
                        val text = resp.body?.string() ?: ""
                        M3uParser.parse(text, Uri.parse(url))
                    }
                }
            }
            setLoading(false)
            res.onSuccess { list ->
                if (list.isEmpty()) {
                    Toast.makeText(this@MainActivity, "播放列表为空", Toast.LENGTH_SHORT).show()
                    return@onSuccess
                }
                UrlStore.addAll(list)
                selectTab(Tab.Url)
                Toast.makeText(this@MainActivity, "已解析 ${list.size} 个频道", Toast.LENGTH_SHORT).show()
            }.onFailure {
                Toast.makeText(this@MainActivity, "解析失败：${it.message}", Toast.LENGTH_LONG).show()
            }
        }
    }

    private fun showSearchDialog() {
        val et = editText("搜索当前列表中的视频名称", searchQuery, InputType.TYPE_CLASS_TEXT)
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
            addView(et)
        }
        AlertDialog.Builder(this)
            .setTitle("搜索")
            .setView(container)
            .setPositiveButton("搜索") { _, _ ->
                searchQuery = et.text.toString().trim()
                applyFilterAndSort()
            }
            .setNeutralButton("清除") { _, _ ->
                searchQuery = ""
                applyFilterAndSort()
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun editText(hint: String, value: String, inputType: Int): EditText {
        return EditText(this).apply {
            this.hint = hint
            setText(value)
            this.inputType = inputType
            setSingleLine(true)
            setTextColor(getColor(R.color.text_primary))
            setHintTextColor(getColor(R.color.text_secondary))
            textSize = 14f
        }
    }

    private fun queryDisplayName(uri: Uri): String? {
        return try {
            contentResolver.query(uri, arrayOf(OpenableColumns.DISPLAY_NAME), null, null, null)?.use { c ->
                if (c.moveToFirst()) c.getString(0) else null
            }
        } catch (_: Exception) {
            null
        }
    }

    private fun hasMediaPermission(): Boolean {
        val perm = if (Build.VERSION.SDK_INT >= 33) {
            Manifest.permission.READ_MEDIA_VIDEO
        } else {
            Manifest.permission.READ_EXTERNAL_STORAGE
        }
        return checkSelfPermission(perm) == PackageManager.PERMISSION_GRANTED
    }

    private fun requestMediaPermission() {
        val perm = if (Build.VERSION.SDK_INT >= 33) {
            Manifest.permission.READ_MEDIA_VIDEO
        } else {
            Manifest.permission.READ_EXTERNAL_STORAGE
        }
        permissionLauncher.launch(perm)
    }
}
