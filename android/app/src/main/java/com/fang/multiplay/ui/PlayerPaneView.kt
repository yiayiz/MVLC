package com.fang.multiplay.ui

import android.annotation.SuppressLint
import android.content.Context
import android.graphics.Color
import android.graphics.Typeface
import android.os.Handler
import android.os.Looper
import android.util.TypedValue
import android.view.GestureDetector
import android.view.ViewConfiguration
import android.view.Gravity
import android.view.MotionEvent
import android.view.View
import android.view.ViewGroup
import android.widget.FrameLayout
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.PopupMenu
import android.widget.ProgressBar
import android.widget.SeekBar
import android.widget.TextView
import androidx.media3.common.C
import androidx.media3.common.PlaybackException
import androidx.media3.common.Player
import androidx.media3.common.VideoSize
import androidx.media3.exoplayer.ExoPlayer
import androidx.media3.ui.AspectRatioFrameLayout
import androidx.media3.ui.CaptionStyleCompat
import androidx.media3.ui.PlayerView
import android.app.Activity
import com.fang.multiplay.AppLog
import com.fang.multiplay.R
import com.fang.multiplay.data.PlayItem
import com.fang.multiplay.data.Settings
import com.fang.multiplay.source.VideoFiles
import kotlin.math.abs

@SuppressLint("ViewConstructor")
class PlayerPaneView(
    context: Context,
    val paneId: Int,
    initialItem: PlayItem,
    private val listener: Listener
) : FrameLayout(context) {

    interface Listener {
        fun onPaneActivated(pane: PlayerPaneView)
        fun onPaneClose(pane: PlayerPaneView)
        fun onPaneMaximizeToggle(pane: PlayerPaneView)
        fun onPaneSpeedChanged(pane: PlayerPaneView, speed: Float)
        fun onPaneAspectChanged(pane: PlayerPaneView, mode: Int)
        fun onPaneMuteChanged(pane: PlayerPaneView, muted: Boolean)
        fun onPaneVideoSize(pane: PlayerPaneView, aspect: Float)
        fun onPaneTracksRequested(pane: PlayerPaneView)
        fun onPaneRetry(pane: PlayerPaneView)
        fun onPaneFavoriteToggle(pane: PlayerPaneView)
        fun onPaneFirstFrame(pane: PlayerPaneView)
        fun onPaneVolumeChanged(pane: PlayerPaneView, volume: Float)
        fun onPaneMoreRequested(pane: PlayerPaneView, anchor: View) {}
        fun onPaneEnded(pane: PlayerPaneView) {}
    }

    var item: PlayItem = initialItem
        private set

    val playerView: PlayerView = PlayerView(context)
    private val touchLayer: View = View(context)
    private val centerBox: LinearLayout = LinearLayout(context)
    private val bigPlay: ImageButton = ImageButton(context)
    private val buffering: ProgressBar = ProgressBar(context)
    private val topBar: LinearLayout = LinearLayout(context)
    private val tvTitle: TextView = TextView(context)
    private val btnFav: ImageButton = ImageButton(context)
    private val btnMax: ImageButton = ImageButton(context)
    private val btnClose: ImageButton = ImageButton(context)
    private val btnMore: ImageButton = ImageButton(context)
    private val bottomBar: LinearLayout = LinearLayout(context)
    private val tvPos: TextView = TextView(context)
    private val seekBar: SeekBar = SeekBar(context)
    private val tvDur: TextView = TextView(context)
    private val btnPlay: ImageButton = ImageButton(context)
    private val btnSpeed: TextView = TextView(context)
    private val btnAspect: ImageButton = ImageButton(context)
    private val btnMute: ImageButton = ImageButton(context)
    private val btnLock: ImageButton = ImageButton(context)
    private val btnTracks: ImageButton = ImageButton(context)
    private val tvBadge: TextView = TextView(context)
    private val errorBox: LinearLayout = LinearLayout(context)
    private val tvError: TextView = TextView(context)
    private val btnRetry: TextView = TextView(context)
    private val lockButton: ImageButton = ImageButton(context)
    private val activeBorder: View = View(context)

    private var player: ExoPlayer? = null
    private var playerListener: Player.Listener? = null

    var speed: Float = Settings.defaultSpeed
        private set
    var aspectMode: Int = Settings.aspectMode
        private set
    var muted: Boolean = false
        private set
    var locked: Boolean = false
        private set
    var active: Boolean = false
        private set
    var favorite: Boolean = false
        private set
    var volumeLevel: Float = 1f
        private set

    private var controlsVisible = true
    private var seeking = false
    private var attached = false
    private var tempSpeedActive = false
    private var speedBeforeTemp = 1f
    private var badgeHideAt = 0L

    private val touchSlop = ViewConfiguration.get(context).scaledTouchSlop
    private var downX = 0f
    private var downY = 0f
    private var gestureMode = 0
    private var seekStartMs = 0L
    private var seekTargetMs = 0L
    private var startVolume = 1f
    private var startBrightness = 0.5f

    private val handler = Handler(Looper.getMainLooper())
    private val hideRunnable = Runnable { hideControls() }
    private val tickRunnable = object : Runnable {
        override fun run() {
            updateProgress()
            if (attached) handler.postDelayed(this, 400)
        }
    }

    private val gestureDetector: GestureDetector

    init {
        setBackgroundColor(Color.BLACK)
        clipChildren = true

        playerView.useController = false
        playerView.setShutterBackgroundColor(Color.BLACK)
        playerView.setKeepContentOnPlayerReset(true)
        playerView.resizeMode = resizeModeFor(aspectMode)
        addView(playerView, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))

        touchLayer.setBackgroundColor(Color.TRANSPARENT)
        addView(touchLayer, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))

        buildCenter()
        buildTopBar()
        buildBottomBar()
        buildErrorBox()
        buildLockButton()

        activeBorder.setBackground(roundedBg(Color.TRANSPARENT, 0f, Color.parseColor("#FF4F9DFF"), dp(2f)))
        activeBorder.isClickable = false
        activeBorder.visibility = View.GONE
        addView(activeBorder, LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.MATCH_PARENT))

        gestureDetector = GestureDetector(context, object : GestureDetector.SimpleOnGestureListener() {
            override fun onDown(e: MotionEvent): Boolean = true

            override fun onSingleTapConfirmed(e: MotionEvent): Boolean {
                listener.onPaneActivated(this@PlayerPaneView)
                if (locked) return true
                toggleControls()
                return true
            }

            override fun onDoubleTap(e: MotionEvent): Boolean {
                listener.onPaneActivated(this@PlayerPaneView)
                if (locked) return true
                togglePlay()
                return true
            }

            override fun onLongPress(e: MotionEvent) {
                if (locked) return
                startTempSpeed()
            }
        })

        touchLayer.setOnTouchListener { _, event ->
            if (locked) {
                return@setOnTouchListener true
            }
            handleTouch(event)
            true
        }

        tvTitle.text = item.title
        tvTitle.setTextColor(Color.WHITE)
        tvTitle.setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
        tvTitle.maxLines = 1
        tvTitle.ellipsize = android.text.TextUtils.TruncateAt.END
        tvTitle.setShadowLayer(3f, 0f, 1f, Color.BLACK)

        updateSpeedLabel()
        updateMuteIcon()
        updateAspectIcon()
        updatePlayIcon()
        showControls()
    }

    private fun dp(v: Float): Int = context.dp(v)

    private fun buildCenter() {
        centerBox.orientation = LinearLayout.VERTICAL
        centerBox.gravity = Gravity.CENTER
        bigPlay.setImageResource(R.drawable.ic_play)
        bigPlay.setBackgroundColor(Color.TRANSPARENT)
        bigPlay.imageTintList = android.content.res.ColorStateList.valueOf(Color.WHITE)
        bigPlay.scaleType = ImageView.ScaleType.FIT_CENTER
        bigPlay.setPadding(dp(10f), dp(10f), dp(10f), dp(10f))
        bigPlay.background = roundedBg(Color.parseColor("#66000000"), dp(28f).toFloat())
        bigPlay.setOnClickListener { togglePlay() }
        centerBox.addView(bigPlay, LinearLayout.LayoutParams(dp(56f), dp(56f)))

        buffering.isIndeterminate = true
        buffering.visibility = View.GONE
        val lp = LinearLayout.LayoutParams(dp(32f), dp(32f))
        lp.topMargin = dp(8f)
        centerBox.addView(buffering, lp)
        addView(centerBox, LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT, Gravity.CENTER))
    }

    private fun buildTopBar() {
        topBar.orientation = LinearLayout.HORIZONTAL
        topBar.gravity = Gravity.CENTER_VERTICAL
        topBar.setPadding(dp(8f), dp(4f), dp(4f), dp(4f))
        topBar.background = roundedBg(Color.parseColor("#99000000"), dp(6f).toFloat())
        topBar.addView(tvTitle, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))

        styleIconButton(btnFav, R.drawable.ic_star_border)
        btnFav.setOnClickListener { listener.onPaneFavoriteToggle(this) }
        topBar.addView(btnFav, LinearLayout.LayoutParams(dp(30f), dp(30f)))

        styleIconButton(btnMax, R.drawable.ic_fullscreen)
        btnMax.setOnClickListener { listener.onPaneMaximizeToggle(this) }
        topBar.addView(btnMax, LinearLayout.LayoutParams(dp(30f), dp(30f)))

        styleIconButton(btnClose, R.drawable.ic_close)
        btnClose.setOnClickListener { listener.onPaneClose(this) }
        topBar.addView(btnClose, LinearLayout.LayoutParams(dp(30f), dp(30f)))

        styleIconButton(btnMore, R.drawable.ic_more_vert)
        btnMore.setOnClickListener { listener.onPaneMoreRequested(this, btnMore) }
        topBar.addView(btnMore, LinearLayout.LayoutParams(dp(30f), dp(30f)))

        val lp = LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT, Gravity.TOP)
        lp.setMargins(dp(6f), dp(6f), dp(6f), 0)
        addView(topBar, lp)
    }

    private fun buildBottomBar() {
        bottomBar.orientation = LinearLayout.VERTICAL
        bottomBar.setPadding(dp(8f), dp(2f), dp(8f), dp(4f))
        bottomBar.background = roundedBg(Color.parseColor("#99000000"), dp(6f).toFloat())

        val seekRow = LinearLayout(context)
        seekRow.orientation = LinearLayout.HORIZONTAL
        seekRow.gravity = Gravity.CENTER_VERTICAL

        tvPos.setTextColor(Color.WHITE)
        tvPos.setTextSize(TypedValue.COMPLEX_UNIT_SP, 10f)
        tvPos.text = "00:00"
        seekRow.addView(tvPos, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT))

        seekBar.max = 1000
        seekBar.setOnSeekBarChangeListener(object : SeekBar.OnSeekBarChangeListener {
            override fun onProgressChanged(seekBar: SeekBar?, progress: Int, fromUser: Boolean) {
                if (fromUser) {
                    val dur = player?.duration ?: 0L
                    if (dur > 0) tvPos.text = VideoFiles.formatDuration(dur * progress / 1000)
                }
            }

            override fun onStartTrackingTouch(seekBar: SeekBar?) {
                seeking = true
                handler.removeCallbacks(hideRunnable)
            }

            override fun onStopTrackingTouch(seekBar: SeekBar?) {
                seeking = false
                val dur = player?.duration ?: 0L
                if (dur > 0 && seekBar != null) {
                    player?.seekTo(dur * seekBar.progress / 1000)
                }
                scheduleHide()
            }
        })
        val seekLp = LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f)
        seekLp.setMargins(dp(4f), 0, dp(4f), 0)
        seekRow.addView(seekBar, seekLp)

        tvDur.setTextColor(Color.WHITE)
        tvDur.setTextSize(TypedValue.COMPLEX_UNIT_SP, 10f)
        tvDur.text = "00:00"
        seekRow.addView(tvDur, LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT))
        bottomBar.addView(seekRow, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))

        val btnRow = LinearLayout(context)
        btnRow.orientation = LinearLayout.HORIZONTAL
        btnRow.gravity = Gravity.CENTER_VERTICAL

        styleIconButton(btnPlay, R.drawable.ic_play)
        btnPlay.setOnClickListener { togglePlay() }
        btnRow.addView(btnPlay, LinearLayout.LayoutParams(dp(26f), dp(26f)))

        btnSpeed.setTextColor(Color.WHITE)
        btnSpeed.setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
        btnSpeed.typeface = Typeface.DEFAULT_BOLD
        btnSpeed.gravity = Gravity.CENTER
        btnSpeed.setPadding(dp(4f), 0, dp(4f), 0)
        btnSpeed.background = roundedBg(Color.parseColor("#33FFFFFF"), dp(4f).toFloat())
        btnSpeed.setOnClickListener { showSpeedMenu() }
        val speedLp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, dp(24f))
        speedLp.setMargins(dp(4f), 0, 0, 0)
        btnRow.addView(btnSpeed, speedLp)

        styleIconButton(btnAspect, R.drawable.ic_aspect)
        btnAspect.setOnClickListener { cycleAspect() }
        btnRow.addView(btnAspect, LinearLayout.LayoutParams(dp(26f), dp(26f)))

        styleIconButton(btnMute, R.drawable.ic_volume_on)
        btnMute.setOnClickListener { toggleMute() }
        btnRow.addView(btnMute, LinearLayout.LayoutParams(dp(26f), dp(26f)))

        styleIconButton(btnTracks, R.drawable.ic_subtitles)
        btnTracks.setOnClickListener { listener.onPaneTracksRequested(this) }
        btnRow.addView(btnTracks, LinearLayout.LayoutParams(dp(26f), dp(26f)))

        styleIconButton(btnLock, R.drawable.ic_lock_open)
        btnLock.setOnClickListener { setLocked(true) }
        btnRow.addView(btnLock, LinearLayout.LayoutParams(dp(26f), dp(26f)))

        tvBadge.setTextColor(Color.WHITE)
        tvBadge.setTextSize(TypedValue.COMPLEX_UNIT_SP, 10f)
        tvBadge.gravity = Gravity.CENTER
        tvBadge.setPadding(dp(6f), dp(2f), dp(6f), dp(2f))
        tvBadge.background = roundedBg(Color.parseColor("#CC4F9DFF"), dp(4f).toFloat())
        tvBadge.visibility = View.GONE
        val badgeLp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        badgeLp.leftMargin = dp(6f)
        btnRow.addView(tvBadge, badgeLp)

        bottomBar.addView(btnRow, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT))

        val lp = LayoutParams(LayoutParams.MATCH_PARENT, LayoutParams.WRAP_CONTENT, Gravity.BOTTOM)
        lp.setMargins(dp(6f), 0, dp(6f), dp(6f))
        addView(bottomBar, lp)
    }

    private fun buildErrorBox() {
        errorBox.orientation = LinearLayout.VERTICAL
        errorBox.gravity = Gravity.CENTER
        errorBox.setPadding(dp(12f), dp(12f), dp(12f), dp(12f))
        errorBox.background = roundedBg(Color.parseColor("#CC1A1A1A"), dp(8f).toFloat())
        tvError.setTextColor(Color.WHITE)
        tvError.setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
        tvError.gravity = Gravity.CENTER
        tvError.maxLines = 4
        errorBox.addView(tvError, LinearLayout.LayoutParams(dp(180f), ViewGroup.LayoutParams.WRAP_CONTENT))

        btnRetry.text = "重试"
        btnRetry.setTextColor(Color.WHITE)
        btnRetry.setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
        btnRetry.gravity = Gravity.CENTER
        btnRetry.setPadding(dp(14f), dp(6f), dp(14f), dp(6f))
        btnRetry.background = roundedBg(Color.parseColor("#FF4F9DFF"), dp(6f).toFloat())
        btnRetry.setOnClickListener { listener.onPaneRetry(this) }
        val lp = LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT)
        lp.topMargin = dp(8f)
        errorBox.addView(btnRetry, lp)
        errorBox.visibility = View.GONE
        addView(errorBox, LayoutParams(LayoutParams.WRAP_CONTENT, LayoutParams.WRAP_CONTENT, Gravity.CENTER))
    }

    private fun buildLockButton() {
        styleIconButton(lockButton, R.drawable.ic_lock)
        lockButton.background = roundedBg(Color.parseColor("#99000000"), dp(16f).toFloat())
        lockButton.setPadding(dp(6f), dp(6f), dp(6f), dp(6f))
        lockButton.setOnClickListener { setLocked(false) }
        lockButton.visibility = View.GONE
        val lp = LayoutParams(dp(32f), dp(32f), Gravity.TOP or Gravity.END)
        lp.setMargins(0, dp(6f), dp(6f), 0)
        addView(lockButton, lp)
    }

    private fun styleIconButton(btn: ImageButton, iconRes: Int) {
        btn.setImageResource(iconRes)
        btn.setBackgroundColor(Color.TRANSPARENT)
        btn.imageTintList = android.content.res.ColorStateList.valueOf(Color.WHITE)
        btn.scaleType = ImageView.ScaleType.FIT_CENTER
        btn.setPadding(dp(4f), dp(4f), dp(4f), dp(4f))
    }

    fun attach(exo: ExoPlayer) {
        player = exo
        playerView.player = exo
        val l = object : Player.Listener {
            override fun onPlaybackStateChanged(playbackState: Int) {
                updatePlayIcon()
                buffering.visibility = if (playbackState == Player.STATE_BUFFERING) View.VISIBLE else View.GONE
                if (playbackState == Player.STATE_READY) {
                    errorBox.visibility = View.GONE
                }
                if (playbackState == Player.STATE_ENDED) {
                    showControls()
                    showBadge("播放结束 · 点播放重播")
                    listener.onPaneEnded(this@PlayerPaneView)
                }
            }

            override fun onRenderedFirstFrame() {
                listener.onPaneFirstFrame(this@PlayerPaneView)
            }

            override fun onIsPlayingChanged(isPlaying: Boolean) {
                updatePlayIcon()
            }

            override fun onVideoSizeChanged(videoSize: VideoSize) {
                if (videoSize.height > 0 && videoSize.width > 0) {
                    val aspect = videoSize.width * videoSize.pixelWidthHeightRatio / videoSize.height
                    listener.onPaneVideoSize(this@PlayerPaneView, aspect)
                }
            }

            override fun onPlayerError(error: PlaybackException) {
                showError(error)
            }
        }
        playerListener = l
        exo.addListener(l)
        exo.setPlaybackSpeed(speed)
        applySubtitleStyle()
        attached = true
        handler.post(tickRunnable)
        updatePlayIcon()
    }

    fun detach() {
        attached = false
        handler.removeCallbacks(tickRunnable)
        handler.removeCallbacks(hideRunnable)
        playerListener?.let { player?.removeListener(it) }
        playerListener = null
        playerView.player = null
        player = null
    }

    fun showError(error: PlaybackException) {
        AppLog.append("player", "${item.title}: ${error.errorCodeName} ${error.cause?.message ?: error.message ?: ""}")
        val msg = when (error.errorCode) {
            PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_FAILED -> "网络连接失败"
            PlaybackException.ERROR_CODE_IO_NETWORK_CONNECTION_TIMEOUT -> "连接超时"
            PlaybackException.ERROR_CODE_IO_BAD_HTTP_STATUS -> "HTTP 错误"
            PlaybackException.ERROR_CODE_IO_FILE_NOT_FOUND -> "文件不存在"
            PlaybackException.ERROR_CODE_DECODER_INIT_FAILED -> "解码器初始化失败"
            PlaybackException.ERROR_CODE_DECODING_FAILED -> "解码失败"
            PlaybackException.ERROR_CODE_PARSING_CONTAINER_MALFORMED -> "文件格式无法解析"
            PlaybackException.ERROR_CODE_PARSING_MANIFEST_MALFORMED -> "播放列表无法解析"
            else -> error.errorCodeName
        }
        showErrorText("$msg\n${error.cause?.message ?: error.message ?: ""}".trim())
    }

    fun showErrorText(text: String) {
        tvError.text = text
        errorBox.visibility = View.VISIBLE
        buffering.visibility = View.GONE
    }

    fun hideError() {
        errorBox.visibility = View.GONE
    }

    fun setMaximized(maximized: Boolean) {
        btnMax.setImageResource(if (maximized) R.drawable.ic_fullscreen_exit else R.drawable.ic_fullscreen)
    }

    fun applyVolume(audible: Boolean) {
        player?.volume = if (audible) volumeLevel else 0f
    }

    fun setFavorite(value: Boolean) {
        favorite = value
        btnFav.setImageResource(if (value) R.drawable.ic_star else R.drawable.ic_star_border)
        btnFav.imageTintList = android.content.res.ColorStateList.valueOf(
            if (value) Color.parseColor("#FFFFC857") else Color.WHITE
        )
    }

    fun togglePlay() {
        val p = player ?: return
        when {
            p.playbackState == Player.STATE_ENDED -> {
                p.seekTo(0)
                p.play()
            }
            p.playbackState == Player.STATE_IDLE -> {
                p.prepare()
                p.playWhenReady = true
            }
            p.isPlaying -> p.pause()
            else -> p.play()
        }
        updatePlayIcon()
        showControls()
    }

    fun setSpeed(value: Float) {
        speed = value
        player?.setPlaybackSpeed(value)
        updateSpeedLabel()
    }

    fun setAspectMode(mode: Int) {
        aspectMode = mode
        playerView.resizeMode = resizeModeFor(mode)
        updateAspectIcon()
    }

    fun setMuted(value: Boolean) {
        muted = value
        updateMuteIcon()
    }

    fun setLocked(value: Boolean) {
        locked = value
        lockButton.visibility = if (value) View.VISIBLE else View.GONE
        if (value) {
            hideControls()
        } else {
            showControls()
        }
    }

    fun setActive(value: Boolean) {
        active = value
        activeBorder.visibility = if (value) View.VISIBLE else View.GONE
    }

    fun setTitle(title: String) {
        tvTitle.text = title
    }

    fun setItem(newItem: PlayItem) {
        item = newItem
        tvTitle.text = newItem.title
    }

    fun applySubtitleStyle() {
        val sizeSp = when (Settings.subtitleSize) {
            Settings.SUBTITLE_SMALL -> 12f
            Settings.SUBTITLE_LARGE -> 20f
            Settings.SUBTITLE_XLARGE -> 26f
            else -> 16f
        }
        try {
            val sv = playerView.subtitleView ?: return
            sv.setStyle(
                CaptionStyleCompat(
                    Color.WHITE,
                    Color.TRANSPARENT,
                    Color.TRANSPARENT,
                    CaptionStyleCompat.EDGE_TYPE_OUTLINE,
                    Color.BLACK,
                    null
                )
            )
            sv.setFixedTextSize(TypedValue.COMPLEX_UNIT_SP, sizeSp)
        } catch (_: Exception) {
        }
    }

    fun setPipMode(inPip: Boolean) {
        if (inPip) {
            topBar.visibility = View.GONE
            bottomBar.visibility = View.GONE
            centerBox.visibility = View.GONE
            lockButton.visibility = View.GONE
            errorBox.visibility = View.GONE
            activeBorder.visibility = View.GONE
            handler.removeCallbacks(hideRunnable)
        } else {
            activeBorder.visibility = if (active) View.VISIBLE else View.GONE
            showControls()
        }
    }

    fun showControls() {
        if (locked) return
        controlsVisible = true
        topBar.visibility = View.VISIBLE
        bottomBar.visibility = View.VISIBLE
        centerBox.visibility = View.VISIBLE
        scheduleHide()
    }

    fun hideControls() {
        controlsVisible = false
        topBar.visibility = View.GONE
        bottomBar.visibility = View.GONE
        centerBox.visibility = View.GONE
        handler.removeCallbacks(hideRunnable)
    }

    fun toggleControls() {
        if (controlsVisible) hideControls() else showControls()
    }

    private fun scheduleHide() {
        handler.removeCallbacks(hideRunnable)
        handler.postDelayed(hideRunnable, 4000)
    }

    private fun resizeModeFor(mode: Int): Int = when (mode) {
        Settings.ASPECT_FILL -> AspectRatioFrameLayout.RESIZE_MODE_ZOOM
        Settings.ASPECT_STRETCH -> AspectRatioFrameLayout.RESIZE_MODE_FILL
        else -> AspectRatioFrameLayout.RESIZE_MODE_FIT
    }

    private fun cycleAspect() {
        val next = when (aspectMode) {
            Settings.ASPECT_FIT -> Settings.ASPECT_FILL
            Settings.ASPECT_FILL -> Settings.ASPECT_STRETCH
            else -> Settings.ASPECT_FIT
        }
        setAspectMode(next)
        listener.onPaneAspectChanged(this, next)
        showBadge(when (next) {
            Settings.ASPECT_FILL -> "画面：填充"
            Settings.ASPECT_STRETCH -> "画面：拉伸"
            else -> "画面：适应"
        })
    }

    private fun toggleMute() {
        setMuted(!muted)
        listener.onPaneMuteChanged(this, muted)
        showBadge(if (muted) "已静音" else "已取消静音")
    }

    private fun showSpeedMenu() {
        val speeds = listOf(0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 2.5f, 3.0f, 4.0f)
        val popup = PopupMenu(context, btnSpeed)
        speeds.forEachIndexed { idx, s ->
            val label = formatSpeed(s)
            popup.menu.add(0, idx, idx, if (s == speed) "✓ $label" else label)
        }
        popup.setOnMenuItemClickListener { mi ->
            val s = speeds[mi.itemId]
            setSpeed(s)
            listener.onPaneSpeedChanged(this, s)
            showBadge("倍速 ${formatSpeed(s)}")
            true
        }
        popup.show()
    }

    private fun formatSpeed(s: Float): String =
        if (s == s.toInt().toFloat()) "${s.toInt()}.0x" else "${s}x"

    private fun updateSpeedLabel() {
        btnSpeed.text = formatSpeed(speed)
    }

    private fun updateMuteIcon() {
        btnMute.setImageResource(if (muted) R.drawable.ic_volume_off else R.drawable.ic_volume_on)
    }

    private fun updateAspectIcon() {
        btnAspect.setImageResource(
            when (aspectMode) {
                Settings.ASPECT_FILL -> R.drawable.ic_fullscreen
                Settings.ASPECT_STRETCH -> R.drawable.ic_aspect
                else -> R.drawable.ic_aspect
            }
        )
    }

    private fun updatePlayIcon() {
        val playing = player?.isPlaying == true
        btnPlay.setImageResource(if (playing) R.drawable.ic_pause else R.drawable.ic_play)
        bigPlay.setImageResource(if (playing) R.drawable.ic_pause else R.drawable.ic_play)
    }

    private fun startTempSpeed() {
        val p = player ?: return
        if (tempSpeedActive) return
        tempSpeedActive = true
        speedBeforeTemp = speed
        p.setPlaybackSpeed(2.0f)
        showBadge("2.0x 快进中")
    }

    private fun stopTempSpeed() {
        if (!tempSpeedActive) return
        tempSpeedActive = false
        player?.setPlaybackSpeed(speedBeforeTemp)
        tvBadge.visibility = View.GONE
    }

    private fun showBadge(text: String) {
        tvBadge.text = text
        tvBadge.visibility = View.VISIBLE
        badgeHideAt = System.currentTimeMillis() + 1500
        handler.postDelayed({
            if (System.currentTimeMillis() >= badgeHideAt && !tempSpeedActive) {
                tvBadge.visibility = View.GONE
            }
        }, 1600)
    }

    private fun handleTouch(event: MotionEvent) {
        when (event.actionMasked) {
            MotionEvent.ACTION_DOWN -> {
                downX = event.x
                downY = event.y
                gestureMode = 0
                gestureDetector.onTouchEvent(event)
            }
            MotionEvent.ACTION_MOVE -> {
                if (gestureMode == 0) {
                    val dx = event.x - downX
                    val dy = event.y - downY
                    if (abs(dx) > touchSlop || abs(dy) > touchSlop) {
                        if (abs(dx) > abs(dy)) {
                            gestureMode = 1
                            seekStartMs = player?.currentPosition ?: 0L
                            seekTargetMs = seekStartMs
                        } else if (downX < width / 2f) {
                            gestureMode = 2
                            startBrightness = currentBrightness()
                        } else {
                            gestureMode = 3
                            startVolume = volumeLevel
                            listener.onPaneActivated(this)
                        }
                        handler.removeCallbacks(hideRunnable)
                    }
                }
                when (gestureMode) {
                    1 -> {
                        val dx = event.x - downX
                        val dur = player?.duration ?: 0L
                        val delta = (dx / width.coerceAtLeast(1) * 90_000f).toLong()
                        var target = seekStartMs + delta
                        if (dur > 0 && dur != C.TIME_UNSET) target = target.coerceIn(0L, dur)
                        seekTargetMs = target.coerceAtLeast(0L)
                        val diff = (seekTargetMs - seekStartMs) / 1000
                        val sign = if (diff >= 0) "+" else ""
                        showBadge("${if (diff >= 0) "快进" else "快退"} ${sign}${diff}s → ${VideoFiles.formatDuration(seekTargetMs)}")
                    }
                    2 -> {
                        val dy = event.y - downY
                        val b = (startBrightness - dy / height.coerceAtLeast(1) * 1.1f).coerceIn(0.02f, 1f)
                        setWindowBrightness(b)
                        showBadge("亮度 ${(b * 100).toInt()}%")
                    }
                    3 -> {
                        val dy = event.y - downY
                        val v = (startVolume - dy / height.coerceAtLeast(1) * 1.1f).coerceIn(0f, 1f)
                        volumeLevel = v
                        player?.volume = v
                        showBadge("音量 ${(v * 100).toInt()}%")
                    }
                }
            }
            MotionEvent.ACTION_UP, MotionEvent.ACTION_CANCEL -> {
                stopTempSpeed()
                if (gestureMode == 1) {
                    player?.seekTo(seekTargetMs)
                    showBadge("已跳转 ${VideoFiles.formatDuration(seekTargetMs)}")
                } else if (gestureMode == 3) {
                    listener.onPaneVolumeChanged(this, volumeLevel)
                }
                if (gestureMode != 0) {
                    val cancel = MotionEvent.obtain(event)
                    cancel.action = MotionEvent.ACTION_CANCEL
                    gestureDetector.onTouchEvent(cancel)
                    cancel.recycle()
                    gestureMode = 0
                    scheduleHide()
                } else {
                    gestureDetector.onTouchEvent(event)
                }
            }
        }
    }

    private fun currentBrightness(): Float {
        val w = (context as? Activity)?.window ?: return 0.5f
        val b = w.attributes.screenBrightness
        return if (b < 0f) 0.5f else b
    }

    private fun setWindowBrightness(value: Float) {
        val w = (context as? Activity)?.window ?: return
        val lp = w.attributes
        lp.screenBrightness = value
        w.attributes = lp
    }

    private fun updateProgress() {
        val p = player ?: return
        val dur = p.duration
        val pos = p.currentPosition.coerceAtLeast(0L)
        if (!seeking) {
            if (dur > 0 && dur != C.TIME_UNSET) {
                seekBar.progress = (pos * 1000 / dur).toInt().coerceIn(0, 1000)
                tvPos.text = VideoFiles.formatDuration(pos)
                tvDur.text = VideoFiles.formatDuration(dur)
                seekBar.isEnabled = p.isCurrentMediaItemSeekable
            } else {
                tvPos.text = VideoFiles.formatDuration(pos)
                tvDur.text = if (p.isCurrentMediaItemLive) "直播" else "--:--"
                seekBar.progress = 0
                seekBar.isEnabled = false
            }
        }
        updatePlayIcon()
    }
}
