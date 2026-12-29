package com.fang.multiplay

import android.app.PictureInPictureParams
import android.content.BroadcastReceiver
import android.content.ContentValues
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.content.pm.ActivityInfo
import android.content.res.Configuration
import android.graphics.Bitmap
import android.media.AudioFocusRequest
import android.media.AudioManager
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.Handler
import android.os.Looper
import android.provider.MediaStore
import android.util.Rational
import android.view.SurfaceView
import android.view.View
import android.widget.EditText
import android.widget.LinearLayout
import android.widget.PopupMenu
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.annotation.OptIn
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import androidx.lifecycle.lifecycleScope
import androidx.media3.common.AudioAttributes
import androidx.media3.common.C
import androidx.media3.common.Player
import androidx.media3.common.TrackSelectionOverride
import androidx.media3.common.util.UnstableApi
import androidx.media3.exoplayer.ExoPlayer
import androidx.window.layout.FoldingFeature
import androidx.window.layout.WindowInfoTracker
import com.fang.multiplay.data.FavoriteStore
import com.fang.multiplay.data.LayoutStore
import com.fang.multiplay.data.MetaStore
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.databinding.ActivityPlayerBinding
import com.fang.multiplay.player.MediaSourceBuilder
import com.fang.multiplay.player.SubtitleHelper
import com.fang.multiplay.ui.LayoutCodec
import com.fang.multiplay.ui.LayoutEngine
import com.fang.multiplay.ui.LayoutNode
import com.fang.multiplay.ui.LayoutPreset
import com.fang.multiplay.ui.PlayerPaneView
import com.fang.multiplay.ui.dp
import kotlinx.coroutines.launch
import java.io.File
import java.io.FileOutputStream
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import kotlin.math.abs

@OptIn(UnstableApi::class)
class PlayerActivity : AppCompatActivity(), PlayerPaneView.Listener {

    companion object {
        const val EXTRA_ITEMS = "items"
        private const val MAX_PANES = 9
    }

    private enum class LayoutMode { AUTO, PRESET, SAVED, CUSTOM }

    private lateinit var binding: ActivityPlayerBinding
    private val panes = LinkedHashMap<Int, PlayerPaneView>()
    private val players = HashMap<Int, ExoPlayer>()
    private val aspects = HashMap<Int, Float>()
    private val paneIndex = HashMap<Int, Int>()
    private var allItems: List<PlayItem> = emptyList()
    private var nextPaneId = 1
    private var currentTree: LayoutNode? = null
    private var layoutMode = LayoutMode.AUTO
    private var preset: LayoutPreset = LayoutPreset.AUTO
    private var savedLayoutId: String? = null
    private var activePaneId: Int? = null
    private var audioMode: Int = Settings.AUDIO_ACTIVE_ONLY
    private var focusedPaneId: Int? = null
    private var draggingDivider = false
    private var lastFoldState: FoldingFeature.State? = null
    private val playingBeforeStop = HashSet<Int>()
    private val externalSubtitles = HashMap<Int, Uri>()
    private var pendingSubtitlePaneId: Int? = null
    private val thumbCaptured = HashSet<Int>()
    private var initialLayoutApplied = false
    private var inPip = false

    // 音频焦点 / 耳机拔出
    private val audioManager by lazy { getSystemService(Context.AUDIO_SERVICE) as AudioManager }
    private var focusRequest: AudioFocusRequest? = null
    private var hasAudioFocus = false
    private var ducked = false
    private val pausedForFocus = HashSet<Int>()
    private var noisyReceiver: BroadcastReceiver? = null

    private val focusListener = AudioManager.OnAudioFocusChangeListener { change ->
        when (change) {
            AudioManager.AUDIOFOCUS_LOSS -> {
                pauseAllForFocus()
                abandonAudioFocus()
            }
            AudioManager.AUDIOFOCUS_LOSS_TRANSIENT -> pauseAllForFocus()
            AudioManager.AUDIOFOCUS_LOSS_TRANSIENT_CAN_DUCK -> {
                ducked = true
                applyAudio()
            }
            AudioManager.AUDIOFOCUS_GAIN -> {
                if (ducked) {
                    ducked = false
                    applyAudio()
                }
                resumeAfterFocus()
            }
        }
    }

    private val subtitlePicker = registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        val paneId = pendingSubtitlePaneId
        pendingSubtitlePaneId = null
        if (uri != null && paneId != null) {
            applyExternalSubtitle(paneId, uri)
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        binding = ActivityPlayerBinding.inflate(layoutInflater)
        setContentView(binding.root)

        allItems = PlayItem.listFromJson(intent.getStringExtra(EXTRA_ITEMS))
        if (allItems.isEmpty()) {
            finish()
            return
        }

        audioMode = Settings.audioMode

        if (Settings.keepScreenOn) {
            window.addFlags(android.view.WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
        WindowInsetsControllerCompat(window, window.decorView).isAppearanceLightStatusBars = false
        WindowInsetsControllerCompat(window, window.decorView).isAppearanceLightNavigationBars = false

        ViewCompat.setOnApplyWindowInsetsListener(binding.root) { v, insets ->
            val bars = insets.getInsets(
                WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout()
            )
            v.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            insets
        }

        setupToolbar()
        setupSplitLayout()

        val initial = allItems.take(MAX_PANES)
        initial.forEachIndexed { index, item ->
            addPane(item, index)
        }
        activePaneId = panes.keys.firstOrNull()
        updateActivePane()
        applyAudio()
        updatePlayAllIcon()

        binding.splitLayout.addOnLayoutChangeListener { _, l, t, r, b, _, _, _, _ ->
            if (r - l > 0 && b - t > 0 && !initialLayoutApplied) {
                binding.splitLayout.post { applyInitialLayout() }
            }
        }
        binding.splitLayout.post { applyInitialLayout() }
        observeFold()
        updateSubtitle()
    }

    private fun setupToolbar() {
        binding.btnBack.setOnClickListener { finish() }
        binding.btnPlayAll.setOnClickListener { togglePlayAll() }
        binding.btnAudioMode.setOnClickListener { cycleAudioMode() }
        binding.btnLayout.setOnClickListener { showLayoutMenu() }
        binding.btnMore.setOnClickListener { showMoreMenu() }
    }

    private fun setupSplitLayout() {
        binding.splitLayout.onDividerDragStart = {
            draggingDivider = true
            layoutMode = LayoutMode.CUSTOM
            updateSubtitle()
        }
        binding.splitLayout.onDividerDragEnd = {
            draggingDivider = false
            currentTree?.let { LayoutStore.saveLastCustom(it) }
            Settings.lastLayout = "custom"
            updateSubtitle()
        }
    }

    private fun applyOrientation() {
        requestedOrientation = when (Settings.orientation) {
            Settings.ORIENT_PORTRAIT -> ActivityInfo.SCREEN_ORIENTATION_PORTRAIT
            Settings.ORIENT_LANDSCAPE -> ActivityInfo.SCREEN_ORIENTATION_LANDSCAPE
            else -> ActivityInfo.SCREEN_ORIENTATION_SENSOR
        }
    }

    private fun addPane(item: PlayItem, index: Int): PlayerPaneView? {
        if (panes.size >= MAX_PANES) return null
        val id = nextPaneId++
        val view = PlayerPaneView(this, id, item, this)
        val player = ExoPlayer.Builder(this).build()
        player.setAudioAttributes(
            AudioAttributes.Builder()
                .setUsage(C.USAGE_MEDIA)
                .setContentType(C.AUDIO_CONTENT_TYPE_MOVIE)
                .build(),
            false
        )
        player.repeatMode = if (Settings.loopOne) Player.REPEAT_MODE_ONE else Player.REPEAT_MODE_OFF
        view.attach(player)
        view.setSpeed(Settings.defaultSpeed)
        view.setAspectMode(Settings.aspectMode)
        view.setFavorite(FavoriteStore.isFavorite(item.uri.toString()))
        panes[id] = view
        players[id] = player
        paneIndex[id] = index
        aspects[id] = LayoutEngine.DEFAULT_ASPECT
        preparePane(id, item)
        ServerStore.addRecent(item)
        MetaStore.addPlay(item.uri.toString())
        return view
    }

    private fun preparePane(id: Int, item: PlayItem, startPosition: Long? = null) {
        val player = players[id] ?: return
        val view = panes[id] ?: return
        try {
            view.hideError()
            if (externalSubtitles[id] == null && Settings.autoSubtitle) {
                val auto = SubtitleHelper.findSameNameSubtitle(this, item.uri, item.title)
                if (auto != null) {
                    externalSubtitles[id] = SubtitleHelper.normalizeExternalSubtitle(this, auto)
                }
            }
            player.setMediaSource(MediaSourceBuilder.build(this, item, externalSubtitles[id]))
            player.prepare()
            player.playWhenReady = true
            val target = startPosition ?: if (Settings.rememberPosition) Settings.getPosition(item.uri.toString()) else 0L
            if (target > 3000) player.seekTo(target)
            requestAudioFocusIfNeeded()
        } catch (e: Exception) {
            AppLog.append("player", "prepare ${item.title} failed: ${e.message}")
            view.showErrorText("无法播放：${e.message ?: e.javaClass.simpleName}")
        }
    }

    private fun applyExternalSubtitle(paneId: Int, uri: Uri) {
        val player = players[paneId] ?: return
        val view = panes[paneId] ?: return
        try {
            contentResolver.takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION)
        } catch (_: Exception) {
        }
        val pos = player.currentPosition
        val wasPlaying = player.playWhenReady
        externalSubtitles[paneId] = SubtitleHelper.normalizeExternalSubtitle(this, uri)
        player.stop()
        preparePane(paneId, view.item, startPosition = pos)
        player.playWhenReady = wasPlaying
        Toast.makeText(this, "已加载字幕：${uri.lastPathSegment ?: "外挂字幕"}", Toast.LENGTH_SHORT).show()
    }

    private fun applyInitialLayout() {
        if (initialLayoutApplied) return
        val ids = panes.keys.toList()
        if (ids.isEmpty() || binding.splitLayout.width <= 0) return
        initialLayoutApplied = true
        layoutMode = LayoutMode.AUTO
        preset = LayoutPreset.AUTO
        savedLayoutId = null
        if (Settings.autoLoadLayout) {
            val last = Settings.lastLayout
            when {
                last == "custom" -> {
                    val lc = LayoutStore.lastCustom()
                    if (lc != null && lc.paneCount == ids.size) {
                        val decoded = LayoutCodec.decode(lc.treeJson, ids)
                        if (decoded != null) {
                            layoutMode = LayoutMode.CUSTOM
                            currentTree = decoded
                        }
                    }
                }
                last.startsWith("saved:") -> {
                    val id = last.removePrefix("saved:")
                    val sl = LayoutStore.get(id)
                    if (sl != null && sl.paneCount == ids.size) {
                        layoutMode = LayoutMode.SAVED
                        savedLayoutId = id
                    }
                }
                last.startsWith("preset:") -> {
                    val name = last.removePrefix("preset:")
                    val p = LayoutPreset.values().firstOrNull { it.name == name }
                    if (p != null && p != LayoutPreset.AUTO && p.expectedCount == ids.size) {
                        layoutMode = LayoutMode.PRESET
                        preset = p
                    }
                }
            }
        }
        if (!Settings.autoLayout && layoutMode == LayoutMode.AUTO) {
            val p = LayoutPreset.forCount(ids.size).firstOrNull { it != LayoutPreset.AUTO }
            if (p != null) {
                layoutMode = LayoutMode.PRESET
                preset = p
            }
        }
        applyLayout()
    }

    private fun applyLayout() {
        val ids = panes.keys.toList()
        if (ids.isEmpty()) return
        val w = binding.splitLayout.width.toFloat()
        val h = binding.splitLayout.height.toFloat()
        if (w <= 0f || h <= 0f) return
        val dividerPx = binding.splitLayout.dividerSize.toFloat()
        var mode = layoutMode
        var t: LayoutNode? = null
        when (mode) {
            LayoutMode.AUTO -> t = LayoutEngine.auto(ids, aspects, w, h, dividerPx)
            LayoutMode.PRESET -> {
                if (preset != LayoutPreset.AUTO && preset.expectedCount == ids.size) {
                    t = LayoutEngine.build(preset, ids, aspects, w, h, dividerPx)
                } else {
                    mode = LayoutMode.AUTO
                    t = LayoutEngine.auto(ids, aspects, w, h, dividerPx)
                }
            }
            LayoutMode.SAVED -> {
                val sl = savedLayoutId?.let { LayoutStore.get(it) }
                if (sl != null && sl.paneCount == ids.size) {
                    t = LayoutCodec.decode(sl.treeJson, ids)
                }
                if (t == null) {
                    mode = LayoutMode.AUTO
                    t = LayoutEngine.auto(ids, aspects, w, h, dividerPx)
                }
            }
            LayoutMode.CUSTOM -> {
                val ct = currentTree
                if (ct != null && ct.leaves().size == ids.size && ct.leaves().map { it.paneId }.toSet() == ids.toSet()) {
                    t = ct
                } else {
                    mode = LayoutMode.AUTO
                    t = LayoutEngine.auto(ids, aspects, w, h, dividerPx)
                }
            }
        }
        layoutMode = mode
        currentTree = t
        focusedPaneId = null
        binding.splitLayout.focusedPaneId = null
        binding.splitLayout.setTree(t, panes)
        panes.values.forEach { it.setMaximized(false) }
        updateSubtitle()
    }

    private fun updateSubtitle() {
        val n = panes.size
        val unfolded = resources.configuration.smallestScreenWidthDp >= 600
        val mode = when (layoutMode) {
            LayoutMode.AUTO -> "自动布局"
            LayoutMode.PRESET -> preset.label
            LayoutMode.SAVED -> "布局：" + (savedLayoutId?.let { LayoutStore.get(it)?.name } ?: "已保存")
            LayoutMode.CUSTOM -> "自定义布局"
        }
        binding.tvSubtitle.text = "$n 画面 · $mode · ${if (unfolded) "展开屏" else "折叠屏"}"
    }

    override fun onConfigurationChanged(newConfig: Configuration) {
        super.onConfigurationChanged(newConfig)
        binding.splitLayout.post {
            if (layoutMode == LayoutMode.AUTO) applyLayout() else updateSubtitle()
        }
    }

    override fun onResume() {
        super.onResume()
        applyOrientation()
        panes.values.forEach { it.applySubtitleStyle() }
    }

    private fun observeFold() {
        try {
            val tracker = WindowInfoTracker.getOrCreate(this)
            lifecycleScope.launch {
                try {
                    tracker.windowLayoutInfo(this@PlayerActivity).collect { info ->
                        val fold = info.displayFeatures.filterIsInstance<FoldingFeature>().firstOrNull()
                        val state = fold?.state
                        if (state != lastFoldState) {
                            lastFoldState = state
                            binding.splitLayout.post {
                                if (layoutMode == LayoutMode.AUTO) applyLayout() else updateSubtitle()
                            }
                        }
                    }
                } catch (_: Exception) {
                }
            }
        } catch (_: Exception) {
        }
    }

    // ================= 音频焦点 =================

    private fun requestAudioFocusIfNeeded() {
        if (hasAudioFocus) return
        try {
            val attrs = android.media.AudioAttributes.Builder()
                .setUsage(android.media.AudioAttributes.USAGE_MEDIA)
                .setContentType(android.media.AudioAttributes.CONTENT_TYPE_MOVIE)
                .build()
            val req = AudioFocusRequest.Builder(AudioManager.AUDIOFOCUS_GAIN)
                .setAudioAttributes(attrs)
                .setAcceptsDelayedFocusGain(false)
                .setWillPauseWhenDucked(false)
                .setOnAudioFocusChangeListener(focusListener)
                .build()
            focusRequest = req
            val res = audioManager.requestAudioFocus(req)
            hasAudioFocus = res == AudioManager.AUDIOFOCUS_REQUEST_GRANTED
        } catch (_: Exception) {
        }
    }

    private fun abandonAudioFocus() {
        if (!hasAudioFocus) return
        try {
            focusRequest?.let { audioManager.abandonAudioFocusRequest(it) }
        } catch (_: Exception) {
        }
        hasAudioFocus = false
    }

    private fun pauseAllForFocus() {
        pausedForFocus.clear()
        for ((id, p) in players) {
            if (p.playWhenReady) {
                pausedForFocus.add(id)
                p.pause()
            }
        }
        updatePlayAllIcon()
    }

    private fun resumeAfterFocus() {
        if (pausedForFocus.isEmpty()) return
        for (id in pausedForFocus) players[id]?.play()
        pausedForFocus.clear()
        updatePlayAllIcon()
    }

    private fun registerNoisyReceiver() {
        if (noisyReceiver != null) return
        val receiver = object : BroadcastReceiver() {
            override fun onReceive(context: Context?, intent: Intent?) {
                if (intent?.action != AudioManager.ACTION_AUDIO_BECOMING_NOISY) return
                pauseAllForFocus()
                pausedForFocus.clear()
            }
        }
        noisyReceiver = receiver
        try {
            val filter = IntentFilter(AudioManager.ACTION_AUDIO_BECOMING_NOISY)
            if (Build.VERSION.SDK_INT >= 33) {
                registerReceiver(receiver, filter, Context.RECEIVER_NOT_EXPORTED)
            } else {
                registerReceiver(receiver, filter)
            }
        } catch (_: Exception) {
            noisyReceiver = null
        }
    }

    private fun unregisterNoisyReceiver() {
        noisyReceiver?.let {
            try {
                unregisterReceiver(it)
            } catch (_: Exception) {
            }
        }
        noisyReceiver = null
    }

    // ================= 播放控制 =================

    private fun togglePlayAll() {
        val anyPlaying = players.values.any { it.playWhenReady }
        players.values.forEach { p ->
            if (anyPlaying) {
                p.pause()
            } else {
                if (p.playbackState == Player.STATE_ENDED) {
                    p.seekTo(0)
                } else if (p.playbackState == Player.STATE_IDLE) {
                    p.prepare()
                }
                p.play()
            }
        }
        if (!anyPlaying) requestAudioFocusIfNeeded()
        updatePlayAllIcon()
    }

    private fun updatePlayAllIcon() {
        val anyPlaying = players.values.any { it.playWhenReady }
        binding.btnPlayAll.setImageResource(if (anyPlaying) R.drawable.ic_pause else R.drawable.ic_play)
    }

    private fun cycleAudioMode() {
        audioMode = when (audioMode) {
            Settings.AUDIO_ALL -> Settings.AUDIO_ACTIVE_ONLY
            Settings.AUDIO_ACTIVE_ONLY -> Settings.AUDIO_MUTE_ALL
            else -> Settings.AUDIO_ALL
        }
        Settings.audioMode = audioMode
        applyAudio()
        val label = when (audioMode) {
            Settings.AUDIO_ALL -> "全部窗格有声"
            Settings.AUDIO_ACTIVE_ONLY -> "仅当前窗格有声"
            else -> "全部静音"
        }
        Toast.makeText(this, label, Toast.LENGTH_SHORT).show()
    }

    private fun applyAudio() {
        for ((id, view) in panes) {
            val audible = when (audioMode) {
                Settings.AUDIO_ALL -> !view.muted
                Settings.AUDIO_MUTE_ALL -> false
                else -> id == activePaneId && !view.muted
            }
            view.applyVolume(audible && !ducked)
        }
        binding.btnAudioMode.setImageResource(
            when (audioMode) {
                Settings.AUDIO_ALL -> R.drawable.ic_volume_on
                Settings.AUDIO_ACTIVE_ONLY -> R.drawable.ic_audio
                else -> R.drawable.ic_volume_off
            }
        )
    }

    private fun updateActivePane() {
        panes.values.forEach { it.setActive(it.paneId == activePaneId) }
        applyAudio()
    }

    // ================= 布局菜单 =================

    private fun showLayoutMenu() {
        val n = panes.size
        val labels = ArrayList<String>()
        val actions = ArrayList<() -> Unit>()

        labels.add(if (layoutMode == LayoutMode.AUTO) "✓ 自动布局" else "自动布局")
        actions.add {
            layoutMode = LayoutMode.AUTO
            preset = LayoutPreset.AUTO
            Settings.lastLayout = "auto"
            Settings.autoLayout = true
            applyLayout()
        }
        for (p in LayoutPreset.forCount(n)) {
            if (p == LayoutPreset.AUTO) continue
            val cur = layoutMode == LayoutMode.PRESET && preset == p
            labels.add((if (cur) "✓ " else "") + p.label)
            actions.add {
                layoutMode = LayoutMode.PRESET
                preset = p
                Settings.lastLayout = "preset:${p.name}"
                Settings.autoLayout = false
                applyLayout()
            }
        }
        val savedForCount = LayoutStore.all().filter { it.paneCount == n }
        for (sl in savedForCount) {
            val cur = layoutMode == LayoutMode.SAVED && savedLayoutId == sl.id
            labels.add((if (cur) "✓ " else "") + "我的布局：${sl.name}")
            actions.add {
                layoutMode = LayoutMode.SAVED
                savedLayoutId = sl.id
                Settings.lastLayout = "saved:${sl.id}"
                applyLayout()
            }
        }
        labels.add("保存当前布局…")
        actions.add { promptSaveLayout() }
        if (LayoutStore.all().isNotEmpty()) {
            labels.add("删除已保存布局…")
            actions.add { promptDeleteLayouts() }
        }
        labels.add("自动加载上次布局：" + if (Settings.autoLoadLayout) "开" else "关")
        actions.add {
            Settings.autoLoadLayout = !Settings.autoLoadLayout
            Toast.makeText(
                this,
                if (Settings.autoLoadLayout) "下次进入将自动加载上次布局" else "已关闭自动加载布局",
                Toast.LENGTH_SHORT
            ).show()
        }
        AlertDialog.Builder(this)
            .setTitle("布局（$n 画面）")
            .setItems(labels.toTypedArray()) { _, which -> actions[which]() }
            .show()
    }

    private fun promptSaveLayout() {
        val tree = currentTree ?: return
        val et = EditText(this).apply {
            hint = "布局名称（如：三路监控）"
            setText("${tree.leaves().size} 画面布局")
            setSelectAllOnFocus(true)
        }
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
            addView(et)
        }
        AlertDialog.Builder(this)
            .setTitle("保存当前布局")
            .setView(container)
            .setPositiveButton("保存") { _, _ ->
                val name = et.text.toString().trim().ifEmpty { "${tree.leaves().size} 画面布局" }
                val saved = LayoutStore.save(name, tree)
                layoutMode = LayoutMode.SAVED
                savedLayoutId = saved.id
                Settings.lastLayout = "saved:${saved.id}"
                updateSubtitle()
                Toast.makeText(this, "已保存布局「$name」，下次自动加载", Toast.LENGTH_SHORT).show()
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun promptDeleteLayouts() {
        val list = LayoutStore.all()
        if (list.isEmpty()) return
        val labels = list.map { "${it.name}（${it.paneCount} 画面）" }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("删除已保存布局")
            .setItems(labels) { _, which ->
                val sl = list[which]
                LayoutStore.delete(sl.id)
                if (savedLayoutId == sl.id) {
                    savedLayoutId = null
                    if (layoutMode == LayoutMode.SAVED) {
                        layoutMode = LayoutMode.AUTO
                        Settings.lastLayout = "auto"
                    }
                    applyLayout()
                }
                Toast.makeText(this, "已删除「${sl.name}」", Toast.LENGTH_SHORT).show()
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun showMoreMenu() {
        val popup = PopupMenu(this, binding.btnMore)
        popup.menu.add(0, 0, 0, "全部倍速…")
        popup.menu.add(0, 1, 1, "全部画面比例（适应/填充/拉伸）")
        popup.menu.add(0, 2, 2, "全部静音 / 取消静音")
        popup.menu.add(0, 3, 3, "循环播放：" + if (Settings.loopOne) "开" else "关")
        popup.menu.add(0, 4, 4, "自动播放下一集：" + if (Settings.autoNext) "开" else "关")
        popup.menu.add(0, 5, 5, "屏幕方向…")
        popup.menu.add(0, 6, 6, "设置")
        popup.menu.add(0, 7, 7, "操作说明")
        popup.setOnMenuItemClickListener { mi ->
            when (mi.itemId) {
                0 -> showGlobalSpeedDialog()
                1 -> cycleAllAspect()
                2 -> toggleAllMute()
                3 -> toggleLoop()
                4 -> {
                    Settings.autoNext = !Settings.autoNext
                    Toast.makeText(this, if (Settings.autoNext) "播放结束后自动切到下一集" else "已关闭自动播放下一集", Toast.LENGTH_SHORT).show()
                }
                5 -> showOrientationDialog()
                6 -> startActivity(Intent(this, SettingsActivity::class.java))
                7 -> showHelpDialog()
            }
            true
        }
        popup.show()
    }

    private fun toggleLoop() {
        Settings.loopOne = !Settings.loopOne
        players.values.forEach {
            it.repeatMode = if (Settings.loopOne) Player.REPEAT_MODE_ONE else Player.REPEAT_MODE_OFF
        }
        Toast.makeText(this, if (Settings.loopOne) "循环播放已开启（单个视频循环）" else "循环播放已关闭", Toast.LENGTH_SHORT).show()
    }

    private fun showOrientationDialog() {
        val options = arrayOf("跟随陀螺仪（自动旋转）", "锁定竖屏", "锁定横屏")
        val current = Settings.orientation
        val labels = options.mapIndexed { i, s -> if (i == current) "✓ $s" else s }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("屏幕方向")
            .setItems(labels) { _, which ->
                Settings.orientation = which
                applyOrientation()
            }
            .show()
    }

    private fun showGlobalSpeedDialog() {
        val labels = arrayOf("0.25x", "0.5x", "0.75x", "1.0x", "1.25x", "1.5x", "1.75x", "2.0x", "2.5x", "3.0x", "4.0x")
        val values = floatArrayOf(0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 2.5f, 3.0f, 4.0f)
        AlertDialog.Builder(this)
            .setTitle("全部窗格倍速")
            .setItems(labels) { _, which ->
                val s = values[which]
                Settings.defaultSpeed = s
                panes.values.forEach { it.setSpeed(s) }
            }
            .show()
    }

    private fun cycleAllAspect() {
        val next = when (Settings.aspectMode) {
            Settings.ASPECT_FIT -> Settings.ASPECT_FILL
            Settings.ASPECT_FILL -> Settings.ASPECT_STRETCH
            else -> Settings.ASPECT_FIT
        }
        Settings.aspectMode = next
        panes.values.forEach { it.setAspectMode(next) }
        Toast.makeText(
            this,
            when (next) {
                Settings.ASPECT_FILL -> "画面：填充"
                Settings.ASPECT_STRETCH -> "画面：拉伸"
                else -> "画面：适应"
            },
            Toast.LENGTH_SHORT
        ).show()
    }

    private fun toggleAllMute() {
        val anyUnmuted = panes.values.any { !it.muted }
        panes.values.forEach { it.setMuted(anyUnmuted) }
        applyAudio()
    }

    private fun showHelpDialog() {
        val msg = """
            单击窗格：显示 / 隐藏控制条
            双击窗格：播放 / 暂停（播放结束后双击可重播）
            长按窗格：临时 2 倍速
            左右滑动窗格：快进 / 快退（最大 ±90 秒）
            左半屏上下滑动：调节亮度
            右半屏上下滑动：调节音量
            拖动分隔条：调整窗格大小（双击分隔条均分）
            窗格右上角 ⋮：播放列表 / 截图 / 外挂字幕 / 重试 / 交换窗格
            布局菜单：自动布局 / 预设布局 / 保存当前布局 / 我的布局
            顶部按钮：全部播放/暂停、声音模式、布局、更多
            单窗格时按 Home 键可进入画中画（可在设置中关闭）
        """.trimIndent()
        AlertDialog.Builder(this)
            .setTitle("操作说明")
            .setMessage(msg)
            .setPositiveButton("知道了", null)
            .show()
    }

    // ================= 窗格菜单 / 播放列表 / 截图 =================

    override fun onPaneMoreRequested(pane: PlayerPaneView, anchor: View) {
        val popup = PopupMenu(this, anchor)
        popup.menu.add(0, 0, 0, "播放列表 / 切换视频…")
        popup.menu.add(0, 1, 1, "截图")
        popup.menu.add(0, 2, 2, "加载外挂字幕…")
        popup.menu.add(0, 3, 3, "重试")
        if (panes.size > 1) popup.menu.add(0, 4, 4, "与其他窗格交换…")
        popup.menu.add(0, 5, 5, "关闭窗格")
        popup.setOnMenuItemClickListener { mi ->
            when (mi.itemId) {
                0 -> showPlaylistDialog(pane)
                1 -> captureScreenshot(pane)
                2 -> {
                    pendingSubtitlePaneId = pane.paneId
                    subtitlePicker.launch(arrayOf("*/*"))
                }
                3 -> onPaneRetry(pane)
                4 -> showSwapDialog(pane)
                5 -> onPaneClose(pane)
            }
            true
        }
        popup.show()
    }

    private fun showPlaylistDialog(pane: PlayerPaneView) {
        if (allItems.isEmpty()) return
        val usedBy = HashMap<Int, Int>()
        for ((pid, idx) in paneIndex) usedBy[idx] = pid
        val labels = allItems.mapIndexed { idx, item ->
            val prefix = when {
                paneIndex[pane.paneId] == idx -> "▶ "
                usedBy.containsKey(idx) -> "窗格 ${panes.keys.toList().indexOf(usedBy[idx]) + 1} · "
                else -> ""
            }
            "$prefix${idx + 1}. ${item.title}"
        }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("播放列表（${allItems.size} 个）")
            .setItems(labels) { _, which ->
                switchPaneToIndex(pane, which)
            }
            .setNeutralButton("下一集") { _, _ ->
                val next = findNextUnused(pane.paneId)
                if (next >= 0) switchPaneToIndex(pane, next)
                else Toast.makeText(this, "没有下一集了", Toast.LENGTH_SHORT).show()
            }
            .setNegativeButton("关闭", null)
            .show()
    }

    private fun findNextUnused(paneId: Int): Int {
        val cur = paneIndex[paneId] ?: return -1
        val used = paneIndex.filterKeys { it != paneId }.values.toSet()
        for (i in cur + 1 until allItems.size) {
            if (i !in used) return i
        }
        return -1
    }

    private fun switchPaneToIndex(pane: PlayerPaneView, index: Int) {
        if (index !in allItems.indices) return
        val id = pane.paneId
        val other = paneIndex.entries.firstOrNull { it.key != id && it.value == index }
        if (other != null) {
            val cur = paneIndex[id] ?: return
            val otherPane = panes[other.key] ?: return
            paneIndex[id] = index
            paneIndex[other.key] = cur
            loadItemIntoPane(pane, allItems[index])
            loadItemIntoPane(otherPane, allItems[cur])
            Toast.makeText(this, "已交换两个窗格的视频", Toast.LENGTH_SHORT).show()
        } else {
            paneIndex[id] = index
            loadItemIntoPane(pane, allItems[index])
        }
    }

    private fun loadItemIntoPane(pane: PlayerPaneView, item: PlayItem) {
        val id = pane.paneId
        savePosition(id)
        externalSubtitles.remove(id)
        thumbCaptured.remove(id)
        pane.setItem(item)
        pane.setFavorite(FavoriteStore.isFavorite(item.uri.toString()))
        preparePane(id, item)
        applyAudio()
        ServerStore.addRecent(item)
        MetaStore.addPlay(item.uri.toString())
    }

    private fun showSwapDialog(pane: PlayerPaneView) {
        val others = panes.values.filter { it.paneId != pane.paneId }
        if (others.isEmpty()) return
        val labels = others.mapIndexed { i, p -> "窗格 ${panes.keys.toList().indexOf(p.paneId) + 1}：${p.item.title}" }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("与哪个窗格交换？")
            .setItems(labels) { _, which ->
                val target = others[which]
                val a = paneIndex[pane.paneId] ?: return@setItems
                val b = paneIndex[target.paneId] ?: return@setItems
                paneIndex[pane.paneId] = b
                paneIndex[target.paneId] = a
                loadItemIntoPane(pane, allItems[b])
                loadItemIntoPane(target, allItems[a])
                Toast.makeText(this, "已交换窗格", Toast.LENGTH_SHORT).show()
            }
            .setNegativeButton("取消", null)
            .show()
    }

    private fun captureScreenshot(pane: PlayerPaneView) {
        val sv = pane.playerView.videoSurfaceView as? SurfaceView
        if (sv == null || sv.width <= 0 || sv.height <= 0) {
            Toast.makeText(this, "当前画面不可截图", Toast.LENGTH_SHORT).show()
            return
        }
        val bmp = Bitmap.createBitmap(sv.width, sv.height, Bitmap.Config.ARGB_8888)
        try {
            android.view.PixelCopy.request(sv, bmp, { result ->
                if (result == android.view.PixelCopy.SUCCESS) {
                    val saved = saveScreenshot(bmp)
                    if (saved != null) {
                        Toast.makeText(this, "截图已保存：$saved", Toast.LENGTH_LONG).show()
                    } else {
                        Toast.makeText(this, "截图保存失败", Toast.LENGTH_SHORT).show()
                    }
                } else {
                    Toast.makeText(this, "截图失败（错误码 $result）", Toast.LENGTH_SHORT).show()
                }
            }, Handler(Looper.getMainLooper()))
        } catch (e: Exception) {
            AppLog.append("screenshot", e.message ?: "")
            Toast.makeText(this, "截图失败：${e.message}", Toast.LENGTH_SHORT).show()
        }
    }

    private fun saveScreenshot(bitmap: Bitmap): String? {
        val name = "MVLC_" + SimpleDateFormat("yyyyMMdd_HHmmss", Locale.US).format(Date()) + ".jpg"
        return try {
            if (Build.VERSION.SDK_INT >= 29) {
                val values = ContentValues().apply {
                    put(MediaStore.Images.Media.DISPLAY_NAME, name)
                    put(MediaStore.Images.Media.MIME_TYPE, "image/jpeg")
                    put(MediaStore.Images.Media.RELATIVE_PATH, Environment.DIRECTORY_PICTURES + "/MVLC")
                    put(MediaStore.Images.Media.IS_PENDING, 1)
                }
                val uri = contentResolver.insert(MediaStore.Images.Media.EXTERNAL_CONTENT_URI, values) ?: return null
                contentResolver.openOutputStream(uri)?.use { bitmap.compress(Bitmap.CompressFormat.JPEG, 92, it) }
                values.clear()
                values.put(MediaStore.Images.Media.IS_PENDING, 0)
                contentResolver.update(uri, values, null, null)
                "Pictures/MVLC/$name"
            } else {
                val base = getExternalFilesDir(Environment.DIRECTORY_PICTURES) ?: filesDir
                val dir = File(base, "MVLC").apply { mkdirs() }
                val f = File(dir, name)
                FileOutputStream(f).use { bitmap.compress(Bitmap.CompressFormat.JPEG, 92, it) }
                f.absolutePath
            }
        } catch (e: Exception) {
            AppLog.append("screenshot", "save failed: ${e.message}")
            null
        }
    }

    // ================= 音轨 / 字幕 =================

    private fun showTracksDialog(pane: PlayerPaneView) {
        val player = players[pane.paneId] ?: return
        val tracks = player.currentTracks
        val labels = ArrayList<String>()
        val actions = ArrayList<() -> Unit>()

        val audioGroups = tracks.groups.filter { it.type == C.TRACK_TYPE_AUDIO }
        val textGroups = tracks.groups.filter { it.type == C.TRACK_TYPE_TEXT }

        labels.add("字幕：自动（默认）")
        actions.add {
            player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
                .clearOverridesOfType(C.TRACK_TYPE_TEXT)
                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
                .build()
        }
        labels.add("字幕：关闭")
        actions.add {
            player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
                .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, true)
                .build()
        }
        for (g in textGroups) {
            for (i in 0 until g.length) {
                val f = g.getTrackFormat(i)
                val name = f.label ?: f.language ?: "字幕 ${i + 1}"
                val sel = g.isSelected && g.isTrackSelected(i)
                labels.add("字幕：$name${if (sel) " ✓" else ""}")
                actions.add {
                    player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
                        .setTrackTypeDisabled(C.TRACK_TYPE_TEXT, false)
                        .setOverrideForType(TrackSelectionOverride(g.mediaTrackGroup, i))
                        .build()
                }
            }
        }
        labels.add("音轨：自动（默认）")
        actions.add {
            player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
                .clearOverridesOfType(C.TRACK_TYPE_AUDIO)
                .build()
        }
        for (g in audioGroups) {
            for (i in 0 until g.length) {
                val f = g.getTrackFormat(i)
                val name = f.label ?: f.language ?: "音轨 ${i + 1}"
                val sel = g.isSelected && g.isTrackSelected(i)
                labels.add("音轨：$name${if (sel) " ✓" else ""}")
                actions.add {
                    player.trackSelectionParameters = player.trackSelectionParameters.buildUpon()
                        .setOverrideForType(TrackSelectionOverride(g.mediaTrackGroup, i))
                        .build()
                }
            }
        }
        labels.add("加载外挂字幕文件（SRT / ASS / VTT，自动识别 GBK/UTF-8）…")
        actions.add {
            pendingSubtitlePaneId = pane.paneId
            subtitlePicker.launch(arrayOf("*/*"))
        }
        AlertDialog.Builder(this)
            .setTitle("音轨 / 字幕 · ${pane.item.title}")
            .setItems(labels.toTypedArray()) { _, which -> actions[which]() }
            .show()
    }

    // ================= 窗格回调 =================

    override fun onPaneActivated(pane: PlayerPaneView) {
        if (activePaneId != pane.paneId) {
            activePaneId = pane.paneId
            updateActivePane()
        }
    }

    override fun onPaneClose(pane: PlayerPaneView) {
        val id = pane.paneId
        savePosition(id)
        pane.detach()
        players.remove(id)?.release()
        panes.remove(id)
        aspects.remove(id)
        paneIndex.remove(id)
        externalSubtitles.remove(id)
        thumbCaptured.remove(id)
        if (panes.isEmpty()) {
            finish()
            return
        }
        if (activePaneId == id) activePaneId = panes.keys.firstOrNull()
        if (focusedPaneId == id) {
            focusedPaneId = null
            binding.splitLayout.focusedPaneId = null
        }
        updateActivePane()
        applyLayout()
    }

    override fun onPaneMaximizeToggle(pane: PlayerPaneView) {
        val id = pane.paneId
        if (focusedPaneId == id) {
            focusedPaneId = null
            binding.splitLayout.focusedPaneId = null
            pane.setMaximized(false)
        } else {
            focusedPaneId = id
            binding.splitLayout.focusedPaneId = id
            panes.values.forEach { it.setMaximized(it.paneId == id) }
        }
        pane.showControls()
        binding.splitLayout.requestLayout()
    }

    override fun onPaneSpeedChanged(pane: PlayerPaneView, speed: Float) {
        Settings.defaultSpeed = speed
    }

    override fun onPaneAspectChanged(pane: PlayerPaneView, mode: Int) {
        Settings.aspectMode = mode
        panes.values.forEach { it.setAspectMode(mode) }
    }

    override fun onPaneMuteChanged(pane: PlayerPaneView, muted: Boolean) {
        applyAudio()
    }

    override fun onPaneVolumeChanged(pane: PlayerPaneView, volume: Float) {
        applyAudio()
    }

    override fun onPaneVideoSize(pane: PlayerPaneView, aspect: Float) {
        val old = aspects[pane.paneId] ?: LayoutEngine.DEFAULT_ASPECT
        aspects[pane.paneId] = aspect
        if (layoutMode == LayoutMode.AUTO && !draggingDivider && panes.size > 1 && abs(old - aspect) > 0.08f) {
            binding.splitLayout.post {
                if (layoutMode == LayoutMode.AUTO && !draggingDivider) applyLayout()
            }
        }
    }

    override fun onPaneTracksRequested(pane: PlayerPaneView) {
        showTracksDialog(pane)
    }

    override fun onPaneRetry(pane: PlayerPaneView) {
        val id = pane.paneId
        players[id]?.let { p ->
            p.stop()
            p.clearMediaItems()
        }
        preparePane(id, pane.item)
        applyAudio()
    }

    override fun onPaneFavoriteToggle(pane: PlayerPaneView) {
        val fav = FavoriteStore.toggle(pane.item)
        pane.setFavorite(fav)
        Toast.makeText(this, if (fav) "已收藏" else "已取消收藏", Toast.LENGTH_SHORT).show()
    }

    override fun onPaneEnded(pane: PlayerPaneView) {
        if (Settings.loopOne || !Settings.autoNext) return
        val next = findNextUnused(pane.paneId)
        if (next >= 0) {
            paneIndex[pane.paneId] = next
            loadItemIntoPane(pane, allItems[next])
        }
    }

    override fun onPaneFirstFrame(pane: PlayerPaneView) {
        val uri = pane.item.uri.toString()
        val dur = players[pane.paneId]?.duration ?: 0L
        if (dur > 0 && dur != C.TIME_UNSET) MetaStore.setDuration(uri, dur)
        if (!Settings.autoThumbnail) return
        if (ThumbStore.has(uri)) return
        if (!thumbCaptured.add(pane.paneId)) return
        binding.splitLayout.postDelayed({ captureThumbnail(pane) }, 1500)
    }

    private fun captureThumbnail(pane: PlayerPaneView) {
        val sv = pane.playerView.videoSurfaceView as? SurfaceView ?: return
        val w = sv.width
        val h = sv.height
        if (w <= 0 || h <= 0) return
        val scale = 480f / maxOf(w, h)
        val bw = maxOf(1, (w * scale).toInt())
        val bh = maxOf(1, (h * scale).toInt())
        val bmp = Bitmap.createBitmap(bw, bh, Bitmap.Config.ARGB_8888)
        try {
            android.view.PixelCopy.request(sv, bmp, { result ->
                if (result == android.view.PixelCopy.SUCCESS) {
                    val aspect = aspects[pane.paneId] ?: (w.toFloat() / h)
                    val cropped = cropToAspect(bmp, aspect)
                    ThumbStore.save(pane.item.uri.toString(), cropped)
                }
            }, Handler(Looper.getMainLooper()))
        } catch (_: Exception) {
        }
    }

    private fun cropToAspect(src: Bitmap, aspect: Float): Bitmap {
        val w = src.width
        val h = src.height
        if (w <= 0 || h <= 0 || aspect <= 0f) return src
        val srcAspect = w.toFloat() / h
        return try {
            if (srcAspect > aspect) {
                val cw = (h * aspect).toInt().coerceIn(1, w)
                val x = (w - cw) / 2
                Bitmap.createBitmap(src, x, 0, cw, h)
            } else {
                val ch = (w / aspect).toInt().coerceIn(1, h)
                val y = (h - ch) / 2
                Bitmap.createBitmap(src, 0, y, w, ch)
            }
        } catch (_: Exception) {
            src
        }
    }

    private fun savePosition(id: Int) {
        val p = players[id] ?: return
        val view = panes[id] ?: return
        val uri = view.item.uri.toString()
        val pos = p.currentPosition
        val dur = p.duration
        if (dur > 0 && dur != C.TIME_UNSET) MetaStore.setDuration(uri, dur)
        if (pos > 0) MetaStore.setPosition(uri, pos)
        if (!Settings.rememberPosition) return
        if (pos > 3000 && dur > 0) {
            Settings.setPosition(uri, pos)
        }
    }

    // ================= 画中画 =================

    override fun onUserLeaveHint() {
        super.onUserLeaveHint()
        if (!Settings.pipEnabled || panes.size != 1 || inPip) return
        if (Build.VERSION.SDK_INT < 26) return
        try {
            val aspect = aspects[panes.keys.first()] ?: LayoutEngine.DEFAULT_ASPECT
            val ratio = aspect.coerceIn(0.42f, 2.39f)
            val params = PictureInPictureParams.Builder()
                .setAspectRatio(Rational((ratio * 1000).toInt(), 1000))
                .build()
            enterPictureInPictureMode(params)
        } catch (_: Exception) {
        }
    }

    override fun onPictureInPictureModeChanged(isInPictureInPictureMode: Boolean, newConfig: Configuration) {
        super.onPictureInPictureModeChanged(isInPictureInPictureMode, newConfig)
        inPip = isInPictureInPictureMode
        binding.toolbar.visibility = if (isInPictureInPictureMode) View.GONE else View.VISIBLE
        panes.values.forEach { it.setPipMode(isInPictureInPictureMode) }
    }

    // ================= 生命周期 =================

    override fun onStart() {
        super.onStart()
        registerNoisyReceiver()
        if (playingBeforeStop.isNotEmpty()) {
            for (id in playingBeforeStop) players[id]?.play()
            playingBeforeStop.clear()
            requestAudioFocusIfNeeded()
        }
        updatePlayAllIcon()
    }

    override fun onStop() {
        super.onStop()
        if (inPip) return
        if (Settings.backgroundPlay) {
            for (id in players.keys) savePosition(id)
            return
        }
        playingBeforeStop.clear()
        for ((id, p) in players) {
            if (p.playWhenReady) playingBeforeStop.add(id)
            p.pause()
            savePosition(id)
        }
        unregisterNoisyReceiver()
        abandonAudioFocus()
    }

    override fun onDestroy() {
        for (id in players.keys.toList()) {
            savePosition(id)
        }
        unregisterNoisyReceiver()
        abandonAudioFocus()
        panes.values.forEach { it.detach() }
        players.values.forEach { it.release() }
        players.clear()
        panes.clear()
        super.onDestroy()
    }
}
