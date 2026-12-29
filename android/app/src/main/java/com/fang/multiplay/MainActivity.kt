package com.fang.multiplay

import android.Manifest
import android.content.Intent
import android.content.pm.ActivityInfo
import android.content.pm.PackageManager
import android.content.res.ColorStateList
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
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.LinearLayoutManager
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.MediaEntry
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
import com.fang.multiplay.ui.dp
import com.fang.multiplay.ui.setVisible
import com.google.android.material.chip.Chip
import kotlinx.coroutines.Dispatchers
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
    private var entries: MutableList<MediaEntry> = ArrayList()
    private var currentTab: Tab = Tab.Local
    private var currentPath: String = ""
    private var searchQuery: String = ""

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
        binding.recycler.layoutManager = LinearLayoutManager(this)
        binding.recycler.adapter = adapter
        binding.recycler.itemAnimator = null

        binding.btnAdd.setOnClickListener { showAddMenu() }
        binding.btnSettings.setOnClickListener { startActivity(Intent(this, SettingsActivity::class.java)) }
        binding.btnSearch.setOnClickListener { showSearchDialog() }
        binding.btnUp.setOnClickListener { goUp() }
        binding.btnSelectAll.setOnClickListener { selectAllVisible() }
        binding.btnClear.setOnClickListener { clearSelection() }
        binding.btnPlay.setOnClickListener { playSelected() }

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

        refreshChips()
        loadCurrent()
        updateBottomBar()
    }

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
        refreshChips()
        loadCurrent()
    }

    private fun loadCurrent() {
        when (val tab = currentTab) {
            is Tab.Local -> loadLocal()
            is Tab.Favorites -> {
                val list = FavoriteStore.all().map { item ->
                    MediaEntry(
                        name = item.title,
                        path = item.uri.toString(),
                        isDirectory = false,
                        sourceId = item.sourceId,
                        uri = item.uri,
                        isVideo = true
                    )
                }
                showEntries(list, if (list.isEmpty()) "还没有收藏，点视频右侧的星标即可收藏" else null)
            }
            is Tab.Recent -> {
                val list = ServerStore.recent().map { item ->
                    MediaEntry(
                        name = item.title,
                        path = item.uri.toString(),
                        isDirectory = false,
                        sourceId = item.sourceId,
                        uri = item.uri,
                        isVideo = true
                    )
                }
                showEntries(list, if (list.isEmpty()) "暂无播放记录" else null)
            }
            is Tab.Url -> {
                val list = UrlStore.all().map { item ->
                    MediaEntry(
                        name = item.title,
                        path = item.uri.toString(),
                        isDirectory = false,
                        sourceId = item.sourceId,
                        uri = item.uri,
                        isVideo = true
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
        lifecycleScope.launch {
            val list = withContext(Dispatchers.IO) { LocalBrowser.queryVideos(this@MainActivity) }
            val filtered = if (searchQuery.isEmpty()) list else list.filter { it.name.contains(searchQuery, true) }
            setLoading(false)
            val empty = when {
                filtered.isNotEmpty() -> null
                searchQuery.isNotEmpty() -> "没有匹配「$searchQuery」的视频"
                else -> "没有找到本地视频，可点右上角 + 选择「系统文件选择」"
            }
            showEntries(filtered, empty)
        }
    }

    private fun loadServer(config: ServerConfig) {
        setLoading(true)
        lifecycleScope.launch {
            val result = withContext(Dispatchers.IO) {
                runCatching { listServer(config, currentPath) }
            }
            setLoading(false)
            result.onSuccess { list ->
                showEntries(list, if (list.isEmpty()) "此文件夹为空" else null)
            }.onFailure { e ->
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
        entries = list.toMutableList()
        adapter.submit(entries, selected.keys, favoriteKeys())
        val showEmpty = entries.isEmpty() && !emptyText.isNullOrEmpty()
        binding.tvEmpty.text = emptyText ?: ""
        binding.tvEmpty.setVisible(showEmpty)
        binding.recycler.setVisible(entries.isNotEmpty())
        updatePathBar()
    }

    private fun setLoading(loading: Boolean) {
        binding.progress.setVisible(loading)
        if (loading) binding.tvEmpty.setVisible(false)
    }

    private fun updatePathBar() {
        val tab = currentTab
        val pathText = when (tab) {
            is Tab.Local -> "本地视频" + if (searchQuery.isNotEmpty()) " · 搜索：$searchQuery" else ""
            is Tab.Favorites -> "我的收藏"
            is Tab.Recent -> "最近播放"
            is Tab.Url -> "网络地址"
            is Tab.Server -> {
                val root = tab.config.name.ifEmpty { tab.config.host }
                val prefix = if (tab.config.type == SourceType.SMB) {
                    "$root / ${tab.config.share.ifEmpty { "?" }}"
                } else {
                    root
                }
                if (currentPath.isEmpty()) prefix else "$prefix / ${currentPath.replace("/", " / ")}"
            }
        }
        binding.tvPath.text = pathText
        binding.btnUp.alpha = if (tab is Tab.Server && currentPath.isNotEmpty()) 1f else 0.3f
        binding.btnSelectAll.setVisible(entries.any { !it.isDirectory })
    }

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
                    .setItems(arrayOf("立即播放", "取消收藏")) { _, which ->
                        if (which == 0) startPlayer(listOf(item))
                        else {
                            FavoriteStore.remove(uri.toString())
                            loadCurrent()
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

    override fun onResume() {
        super.onResume()
        applyOrientation()
        if (::adapter.isInitialized) {
            adapter.setFavorites(favoriteKeys())
            adapter.notifyDataSetChanged()
        }
    }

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
        val et = editText("搜索本地视频名称", searchQuery, InputType.TYPE_CLASS_TEXT)
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
            addView(et)
        }
        AlertDialog.Builder(this)
            .setTitle("搜索")
            .setView(container)
            .setPositiveButton("搜索") { _, _ ->
                searchQuery = et.text.toString().trim()
                if (currentTab != Tab.Local) selectTab(Tab.Local) else loadCurrent()
            }
            .setNeutralButton("清除") { _, _ ->
                searchQuery = ""
                if (currentTab != Tab.Local) selectTab(Tab.Local) else loadCurrent()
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
