package com.fang.multiplay

import android.content.res.Configuration
import android.graphics.Color
import android.graphics.Typeface
import android.os.Bundle
import android.text.InputType
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.EditText
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.RadioButton
import android.widget.RadioGroup
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.appcompat.app.AppCompatDelegate
import androidx.appcompat.widget.SwitchCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import com.fang.multiplay.data.AppLock
import com.fang.multiplay.data.BackupManager
import com.fang.multiplay.data.LayoutStore
import com.fang.multiplay.data.MetaStore
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.ui.ThumbLoader
import com.fang.multiplay.ui.dp
import com.fang.multiplay.ui.roundedBg

class SettingsActivity : AppCompatActivity() {

    private lateinit var content: LinearLayout

    private val exportBackupLauncher = registerForActivityResult(ActivityResultContracts.CreateDocument("application/json")) { uri ->
        if (uri == null) return@registerForActivityResult
        try {
            contentResolver.openOutputStream(uri)?.use { it.write(BackupManager.exportJson().toByteArray(Charsets.UTF_8)) }
            Toast.makeText(this, "备份已导出（包含服务器密码，请妥善保管）", Toast.LENGTH_LONG).show()
        } catch (e: Exception) {
            Toast.makeText(this, "导出失败：${e.message}", Toast.LENGTH_LONG).show()
        }
    }

    private val importBackupLauncher = registerForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@registerForActivityResult
        try {
            val text = contentResolver.openInputStream(uri)?.use { it.readBytes().toString(Charsets.UTF_8) }
            if (text.isNullOrEmpty()) {
                Toast.makeText(this, "文件为空", Toast.LENGTH_SHORT).show()
                return@registerForActivityResult
            }
            val res = BackupManager.importJson(text)
            AppLog.append("backup", "imported servers=${res.servers} favorites=${res.favorites} urls=${res.urls}")
            Toast.makeText(this, "已导入：${res.servers} 个服务器、${res.favorites} 个收藏、${res.urls} 个地址", Toast.LENGTH_LONG).show()
            buildUi()
        } catch (e: Exception) {
            AppLog.append("backup", "import failed: ${e.message}")
            Toast.makeText(this, "导入失败：${e.message}", Toast.LENGTH_LONG).show()
        }
    }

    private val exportLogLauncher = registerForActivityResult(ActivityResultContracts.CreateDocument("text/plain")) { uri ->
        if (uri == null) return@registerForActivityResult
        try {
            contentResolver.openOutputStream(uri)?.use { it.write(AppLog.readAll().toByteArray(Charsets.UTF_8)) }
            Toast.makeText(this, "日志已导出", Toast.LENGTH_SHORT).show()
        } catch (e: Exception) {
            Toast.makeText(this, "导出失败：${e.message}", Toast.LENGTH_LONG).show()
        }
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)

        val root = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(getColor(R.color.bg))
        }
        ViewCompat.setOnApplyWindowInsetsListener(root) { v, insets ->
            val bars = insets.getInsets(
                WindowInsetsCompat.Type.systemBars() or WindowInsetsCompat.Type.displayCutout()
            )
            v.setPadding(bars.left, bars.top, bars.right, bars.bottom)
            insets
        }

        val toolbar = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(dp(4f), 0, dp(8f), 0)
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(52f))
        }
        val btnBack = ImageButton(this).apply {
            setImageResource(R.drawable.ic_back)
            setBackgroundColor(Color.TRANSPARENT)
            imageTintList = android.content.res.ColorStateList.valueOf(getColor(R.color.text_primary))
            scaleType = ImageView.ScaleType.FIT_CENTER
            setPadding(dp(8f), dp(8f), dp(8f), dp(8f))
            setOnClickListener { finish() }
        }
        toolbar.addView(btnBack, LinearLayout.LayoutParams(dp(40f), dp(40f)))
        val tvTitle = TextView(this).apply {
            text = "设置"
            setTextColor(getColor(R.color.text_primary))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 19f)
            typeface = Typeface.DEFAULT_BOLD
            setPadding(dp(6f), 0, 0, 0)
        }
        toolbar.addView(tvTitle, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        root.addView(toolbar)

        val scroll = ScrollView(this)
        content = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(12f), dp(4f), dp(12f), dp(24f))
        }
        scroll.addView(content)
        root.addView(scroll, LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, 0, 1f))
        setContentView(root)

        buildUi()
    }

    override fun onResume() {
        super.onResume()
        val dark = (resources.configuration.uiMode and Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES
        val controller = WindowInsetsControllerCompat(window, window.decorView)
        controller.isAppearanceLightStatusBars = !dark
        controller.isAppearanceLightNavigationBars = !dark
    }

    private fun buildUi() {
        content.removeAllViews()

        // ---- 外观 ----
        val lookCard = card("外观")
        addRow(lookCard, "主题", themeLabel(Settings.themeMode)) {
            val labels = arrayOf("跟随系统", "深色", "浅色")
            AlertDialog.Builder(this)
                .setTitle("主题")
                .setItems(labels) { _, which ->
                    Settings.themeMode = which
                    AppCompatDelegate.setDefaultNightMode(
                        when (which) {
                            Settings.THEME_LIGHT -> AppCompatDelegate.MODE_NIGHT_NO
                            Settings.THEME_SYSTEM -> AppCompatDelegate.MODE_NIGHT_FOLLOW_SYSTEM
                            else -> AppCompatDelegate.MODE_NIGHT_YES
                        }
                    )
                    buildUi()
                }
                .show()
        }
        addRow(lookCard, "字幕大小", subtitleSizeLabel(Settings.subtitleSize)) {
            val labels = arrayOf("小", "中", "大", "特大")
            AlertDialog.Builder(this)
                .setTitle("字幕大小")
                .setItems(labels) { _, which ->
                    Settings.subtitleSize = which
                    buildUi()
                }
                .show()
        }
        content.addView(lookCard)

        // ---- 屏幕方向 ----
        val orientCard = card("屏幕方向")
        val rg = RadioGroup(this)
        rg.orientation = RadioGroup.VERTICAL
        val options = listOf(
            Settings.ORIENT_AUTO to "跟随陀螺仪（自动旋转）",
            Settings.ORIENT_PORTRAIT to "锁定竖屏",
            Settings.ORIENT_LANDSCAPE to "锁定横屏"
        )
        options.forEach { (value, label) ->
            val rb = RadioButton(this).apply {
                id = View.generateViewId()
                text = label
                setTextColor(getColor(R.color.text_primary))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f)
                isChecked = Settings.orientation == value
                tag = value
                setPadding(dp(4f), dp(4f), dp(4f), dp(4f))
            }
            rg.addView(rb)
        }
        rg.setOnCheckedChangeListener { group, checkedId ->
            val rb = group.findViewById<RadioButton>(checkedId)
            val value = rb?.tag as? Int ?: return@setOnCheckedChangeListener
            Settings.orientation = value
        }
        orientCard.addView(rg)
        content.addView(orientCard)

        // ---- 播放 ----
        val playCard = card("播放")
        addRow(playCard, "默认倍速", formatSpeed(Settings.defaultSpeed)) {
            val speeds = floatArrayOf(0.25f, 0.5f, 0.75f, 1.0f, 1.25f, 1.5f, 1.75f, 2.0f, 2.5f, 3.0f, 4.0f)
            val labels = speeds.map { formatSpeed(it) }.toTypedArray()
            AlertDialog.Builder(this)
                .setTitle("默认倍速")
                .setItems(labels) { _, which ->
                    Settings.defaultSpeed = speeds[which]
                    buildUi()
                }
                .show()
        }
        addRow(playCard, "默认画面比例", aspectLabel(Settings.aspectMode)) {
            val labels = arrayOf("适应（完整显示）", "填充（裁切铺满）", "拉伸（铺满变形）")
            AlertDialog.Builder(this)
                .setTitle("默认画面比例")
                .setItems(labels) { _, which ->
                    Settings.aspectMode = which
                    buildUi()
                }
                .show()
        }
        addRow(playCard, "声音模式", audioLabel(Settings.audioMode)) {
            val labels = arrayOf("全部窗格有声", "仅当前窗格有声", "全部静音")
            AlertDialog.Builder(this)
                .setTitle("声音模式")
                .setItems(labels) { _, which ->
                    Settings.audioMode = which
                    buildUi()
                }
                .show()
        }
        addSwitch(playCard, "自动播放下一集", "播放结束后自动切到列表里下一个未在播放的视频", Settings.autoNext) {
            Settings.autoNext = it
        }
        addSwitch(playCard, "自动加载同名字幕", "本地视频自动加载同目录同名的 .srt / .ass / .vtt 字幕", Settings.autoSubtitle) {
            Settings.autoSubtitle = it
        }
        addSwitch(playCard, "画中画", "单窗格播放时按 Home 键进入画中画小窗", Settings.pipEnabled) {
            Settings.pipEnabled = it
        }
        addSwitch(playCard, "后台播放", "切到后台或锁屏时继续播放声音（部分系统可能限制后台运行）", Settings.backgroundPlay) {
            Settings.backgroundPlay = it
        }
        addSwitch(playCard, "自动生成预览图", "播放开始后自动截取一帧作为视频预览图", Settings.autoThumbnail) {
            Settings.autoThumbnail = it
        }
        addSwitch(playCard, "记忆播放进度", "自动记住每个视频的播放位置，下次继续播放", Settings.rememberPosition) {
            Settings.rememberPosition = it
        }
        addSwitch(playCard, "保持屏幕常亮", "播放时屏幕不自动熄灭", Settings.keepScreenOn) {
            Settings.keepScreenOn = it
        }
        content.addView(playCard)

        // ---- 布局 ----
        val layoutCard = card("布局")
        addSwitch(layoutCard, "自动布局", "按视频横竖比例与屏幕尺寸自动排布窗格", Settings.autoLayout) {
            Settings.autoLayout = it
        }
        addSwitch(layoutCard, "自动加载上次布局", "下次进入多屏播放时自动恢复上次使用的布局", Settings.autoLoadLayout) {
            Settings.autoLoadLayout = it
        }
        addRow(layoutCard, "已保存布局", "${LayoutStore.all().size} 个") {
            showSavedLayoutsDialog()
        }
        addRow(layoutCard, "清除上次自定义布局", "") {
            LayoutStore.clearLastCustom()
            if (Settings.lastLayout == "custom") Settings.lastLayout = "auto"
            Toast.makeText(this, "已清除", Toast.LENGTH_SHORT).show()
            buildUi()
        }
        content.addView(layoutCard)

        // ---- 应用锁 ----
        val lockCard = card("应用锁")
        addSwitch(lockCard, "应用锁", "打开或回到应用时需要输入 4 位 PIN", Settings.appLockEnabled && AppLock.isSet()) { on ->
            if (on) {
                if (AppLock.isSet()) {
                    Settings.appLockEnabled = true
                } else {
                    promptNewPin("设置应用锁密码") {
                        Settings.appLockEnabled = true
                        buildUi()
                    }
                }
            } else {
                if (AppLock.isSet()) {
                    promptVerifyPin("验证当前密码以关闭应用锁") {
                        AppLock.clear()
                        Settings.appLockEnabled = false
                        buildUi()
                    }
                } else {
                    Settings.appLockEnabled = false
                }
            }
        }
        if (AppLock.isSet()) {
            addRow(lockCard, "修改应用锁密码", "") {
                promptVerifyPin("验证当前密码") {
                    promptNewPin("设置新密码") { buildUi() }
                }
            }
            addRow(lockCard, "锁定时长", lockTimeoutLabel(Settings.lockTimeoutSec)) {
                val labels = arrayOf("切到后台立即锁定", "1 分钟后锁定", "5 分钟后锁定")
                val values = intArrayOf(0, 60, 300)
                AlertDialog.Builder(this)
                    .setTitle("锁定时长")
                    .setItems(labels) { _, which ->
                        Settings.lockTimeoutSec = values[which]
                        buildUi()
                    }
                    .show()
            }
        }
        content.addView(lockCard)

        // ---- 数据 ----
        val dataCard = card("数据")
        addRow(dataCard, "清除预览图缓存", "${ThumbStore.count()} 张") {
            ThumbStore.clear()
            ThumbLoader.clearMemory()
            Toast.makeText(this, "预览图缓存已清除", Toast.LENGTH_SHORT).show()
            buildUi()
        }
        addRow(dataCard, "清除最近播放", "${ServerStore.recent().size} 条") {
            ServerStore.clearRecent()
            Toast.makeText(this, "最近播放已清除", Toast.LENGTH_SHORT).show()
            buildUi()
        }
        addRow(dataCard, "清除播放统计", "时长 / 进度 / 次数") {
            MetaStore.clear()
            Toast.makeText(this, "播放统计已清除", Toast.LENGTH_SHORT).show()
            buildUi()
        }
        addRow(dataCard, "导出备份", "服务器 / 收藏 / 地址（JSON）") {
            exportBackupLauncher.launch("MVLC-backup.json")
        }
        addRow(dataCard, "导入备份", "从 JSON 恢复") {
            importBackupLauncher.launch(arrayOf("application/json", "text/*", "*/*"))
        }
        addRow(dataCard, "导出日志", "排查问题时使用") {
            exportLogLauncher.launch("MVLC-log.txt")
        }
        addRow(dataCard, "清除日志", "") {
            AppLog.clear()
            Toast.makeText(this, "日志已清除", Toast.LENGTH_SHORT).show()
        }
        content.addView(dataCard)

        // ---- 关于 ----
        val aboutCard = card("关于")
        val about = TextView(this).apply {
            text = "MVLC 1.1.0 · 多屏播放器\n基于 Media3 / ExoPlayer\n支持 WebDAV、SMB、HTTP(S)、m3u8(HLS)、DASH、本地文件\n缩略图墙 · 折叠屏自动布局 · 播放列表 · 收藏分组 · 截图 · 画中画 · 应用锁 · 浅色主题"
            setTextColor(getColor(R.color.text_secondary))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
            setLineSpacing(dp(3f).toFloat(), 1f)
        }
        aboutCard.addView(about)
        content.addView(aboutCard)
    }

    // ================= 应用锁 =================

    private fun promptNewPin(title: String, onDone: () -> Unit) {
        val et = pinEdit("输入 4 位数字密码")
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
            addView(et)
        }
        AlertDialog.Builder(this)
            .setTitle(title)
            .setView(container)
            .setPositiveButton("确定") { _, _ ->
                val pin = et.text.toString().trim()
                if (pin.length != 4 || pin.any { !it.isDigit() }) {
                    Toast.makeText(this, "请输入 4 位数字", Toast.LENGTH_SHORT).show()
                    return@setPositiveButton
                }
                AppLock.setPin(pin)
                Toast.makeText(this, "应用锁密码已设置", Toast.LENGTH_SHORT).show()
                onDone()
            }
            .setNegativeButton("取消") { _, _ -> buildUi() }
            .show()
    }

    private fun promptVerifyPin(title: String, onOk: () -> Unit) {
        val et = pinEdit("输入当前密码")
        val container = LinearLayout(this).apply {
            setPadding(dp(20f), dp(8f), dp(20f), dp(4f))
            addView(et)
        }
        AlertDialog.Builder(this)
            .setTitle(title)
            .setView(container)
            .setPositiveButton("确定") { _, _ ->
                if (AppLock.verify(et.text.toString().trim())) onOk()
                else Toast.makeText(this, "密码错误", Toast.LENGTH_SHORT).show()
            }
            .setNegativeButton("取消") { _, _ -> buildUi() }
            .show()
    }

    private fun pinEdit(hint: String): EditText = EditText(this).apply {
        this.hint = hint
        inputType = InputType.TYPE_CLASS_NUMBER or InputType.TYPE_NUMBER_VARIATION_PASSWORD
        setSingleLine(true)
        setTextColor(getColor(R.color.text_primary))
        setHintTextColor(getColor(R.color.text_secondary))
        textSize = 16f
    }

    // ================= 通用控件 =================

    private fun card(title: String): LinearLayout {
        val card = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setPadding(dp(14f), dp(10f), dp(14f), dp(10f))
            background = roundedBg(getColor(R.color.surface), dp(12f).toFloat())
            layoutParams = LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT).apply {
                topMargin = dp(10f)
            }
        }
        val tv = TextView(this).apply {
            text = title
            setTextColor(getColor(R.color.accent))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
            typeface = Typeface.DEFAULT_BOLD
            setPadding(0, 0, 0, dp(4f))
        }
        card.addView(tv)
        return card
    }

    private fun addRow(parent: LinearLayout, title: String, value: String, onClick: () -> Unit) {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(10f), 0, dp(10f))
            isClickable = true
            setOnClickListener { onClick() }
        }
        val tv = TextView(this).apply {
            text = title
            setTextColor(getColor(R.color.text_primary))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f)
        }
        row.addView(tv, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val tvValue = TextView(this).apply {
            text = value
            setTextColor(getColor(R.color.text_secondary))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 13f)
        }
        row.addView(tvValue)
        val arrow = ImageView(this).apply {
            setImageResource(R.drawable.ic_chevron_right)
            imageTintList = android.content.res.ColorStateList.valueOf(getColor(R.color.text_secondary))
            setPadding(dp(4f), 0, 0, 0)
        }
        row.addView(arrow, LinearLayout.LayoutParams(dp(20f), dp(20f)))
        parent.addView(row)
    }

    private fun addSwitch(parent: LinearLayout, title: String, subtitle: String, checked: Boolean, onChange: (Boolean) -> Unit) {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setPadding(0, dp(8f), 0, dp(8f))
        }
        val texts = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL }
        texts.addView(TextView(this).apply {
            text = title
            setTextColor(getColor(R.color.text_primary))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 14f)
        })
        if (subtitle.isNotEmpty()) {
            texts.addView(TextView(this).apply {
                text = subtitle
                setTextColor(getColor(R.color.text_secondary))
                setTextSize(TypedValue.COMPLEX_UNIT_SP, 11f)
                setPadding(0, dp(2f), 0, 0)
            })
        }
        row.addView(texts, LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f))
        val sw = SwitchCompat(this).apply {
            isChecked = checked
            setOnCheckedChangeListener { _, isChecked -> onChange(isChecked) }
        }
        row.addView(sw)
        parent.addView(row)
    }

    private fun showSavedLayoutsDialog() {
        val list = LayoutStore.all()
        if (list.isEmpty()) {
            Toast.makeText(this, "还没有保存的布局，可在多屏播放的布局菜单中保存", Toast.LENGTH_LONG).show()
            return
        }
        val labels = list.map { "${it.name}（${it.paneCount} 画面）" }.toTypedArray()
        AlertDialog.Builder(this)
            .setTitle("已保存布局（点击删除）")
            .setItems(labels) { _, which ->
                val sl = list[which]
                LayoutStore.delete(sl.id)
                if (Settings.lastLayout == "saved:${sl.id}") Settings.lastLayout = "auto"
                Toast.makeText(this, "已删除「${sl.name}」", Toast.LENGTH_SHORT).show()
                buildUi()
            }
            .setNegativeButton("关闭", null)
            .show()
    }

    private fun formatSpeed(s: Float): String =
        if (s == s.toInt().toFloat()) "${s.toInt()}.0x" else "${s}x"

    private fun aspectLabel(mode: Int): String = when (mode) {
        Settings.ASPECT_FILL -> "填充"
        Settings.ASPECT_STRETCH -> "拉伸"
        else -> "适应"
    }

    private fun audioLabel(mode: Int): String = when (mode) {
        Settings.AUDIO_ALL -> "全部窗格有声"
        Settings.AUDIO_MUTE_ALL -> "全部静音"
        else -> "仅当前窗格有声"
    }

    private fun themeLabel(mode: Int): String = when (mode) {
        Settings.THEME_LIGHT -> "浅色"
        Settings.THEME_SYSTEM -> "跟随系统"
        else -> "深色"
    }

    private fun subtitleSizeLabel(mode: Int): String = when (mode) {
        Settings.SUBTITLE_SMALL -> "小"
        Settings.SUBTITLE_LARGE -> "大"
        Settings.SUBTITLE_XLARGE -> "特大"
        else -> "中"
    }

    private fun lockTimeoutLabel(sec: Int): String = when {
        sec <= 0 -> "立即"
        sec >= 300 -> "5 分钟"
        else -> "1 分钟"
    }
}
