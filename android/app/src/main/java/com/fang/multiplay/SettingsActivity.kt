package com.fang.multiplay

import android.graphics.Color
import android.graphics.Typeface
import android.os.Bundle
import android.util.TypedValue
import android.view.Gravity
import android.view.View
import android.view.ViewGroup
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.LinearLayout
import android.widget.RadioButton
import android.widget.RadioGroup
import android.widget.ScrollView
import android.widget.TextView
import android.widget.Toast
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.appcompat.widget.SwitchCompat
import androidx.core.view.ViewCompat
import androidx.core.view.WindowInsetsCompat
import com.fang.multiplay.data.LayoutStore
import com.fang.multiplay.data.ServerStore
import com.fang.multiplay.data.Settings
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.ui.dp
import com.fang.multiplay.ui.roundedBg

class SettingsActivity : AppCompatActivity() {

    private lateinit var content: LinearLayout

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

    private fun buildUi() {
        content.removeAllViews()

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

        // ---- 数据 ----
        val dataCard = card("数据")
        addRow(dataCard, "清除预览图缓存", "${ThumbStore.count()} 张") {
            ThumbStore.clear()
            Toast.makeText(this, "预览图缓存已清除", Toast.LENGTH_SHORT).show()
            buildUi()
        }
        addRow(dataCard, "清除最近播放", "${ServerStore.recent().size} 条") {
            ServerStore.clearRecent()
            Toast.makeText(this, "最近播放已清除", Toast.LENGTH_SHORT).show()
            buildUi()
        }
        content.addView(dataCard)

        // ---- 关于 ----
        val aboutCard = card("关于")
        val about = TextView(this).apply {
            text = "MVLC 1.0.0 · 多屏播放器\n基于 Media3 / ExoPlayer\n支持 WebDAV、SMB、HTTP(S)、m3u8(HLS)、DASH、本地文件\n一屏多窗格播放 · 折叠屏自动布局 · 倍速 · 字幕 · 收藏 · 预览图"
            setTextColor(getColor(R.color.text_secondary))
            setTextSize(TypedValue.COMPLEX_UNIT_SP, 12f)
            setLineSpacing(dp(3f).toFloat(), 1f)
        }
        aboutCard.addView(about)
        content.addView(aboutCard)
    }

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
}
