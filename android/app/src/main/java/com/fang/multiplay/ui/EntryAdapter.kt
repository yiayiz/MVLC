package com.fang.multiplay.ui

import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.Color
import android.os.Handler
import android.os.Looper
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.ImageView
import android.widget.LinearLayout
import androidx.recyclerview.widget.RecyclerView
import com.fang.multiplay.R
import com.fang.multiplay.data.MediaEntry
import com.fang.multiplay.data.ThumbStore
import com.fang.multiplay.databinding.ItemEntryBinding
import com.fang.multiplay.source.VideoFiles
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale
import java.util.concurrent.Executors

class EntryAdapter(
    private val onClick: (MediaEntry) -> Unit,
    private val onLongClick: (MediaEntry) -> Unit,
    private val onFavoriteClick: (MediaEntry) -> Unit
) : RecyclerView.Adapter<EntryAdapter.VH>() {

    private var items: List<MediaEntry> = emptyList()
    private var selected: Set<String> = emptySet()
    private var favorites: Set<String> = emptySet()

    fun submit(list: List<MediaEntry>, selectedKeys: Set<String>, favoriteKeys: Set<String>) {
        items = list
        selected = selectedKeys
        favorites = favoriteKeys
        notifyDataSetChanged()
    }

    fun setSelected(keys: Set<String>) {
        selected = keys
        notifyDataSetChanged()
    }

    fun setFavorites(keys: Set<String>) {
        favorites = keys
        notifyDataSetChanged()
    }

    class VH(val binding: ItemEntryBinding) : RecyclerView.ViewHolder(binding.root)

    companion object {
        private val thumbExecutor = Executors.newFixedThreadPool(2) { r ->
            Thread(r, "mvlc-thumb-loader").apply { isDaemon = true }
        }
        private val mainHandler = Handler(Looper.getMainLooper())
    }

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH =
        VH(ItemEntryBinding.inflate(LayoutInflater.from(parent.context), parent, false))

    override fun getItemCount(): Int = items.size

    override fun onBindViewHolder(holder: VH, position: Int) {
        val e = items[position]
        val b = holder.binding
        val ctx = b.root.context
        val density = ctx.resources.displayMetrics.density
        fun dp(v: Int): Int = (v * density + 0.5f).toInt()

        b.tvName.text = e.name
        val key = e.uri?.toString() ?: e.path

        if (e.isDirectory) {
            setIconSize(b.ivIcon, dp(28), dp(28))
            b.ivIcon.setImageResource(R.drawable.ic_folder)
            b.ivIcon.imageTintList = ColorStateList.valueOf(ctx.getColor(R.color.accent))
            b.ivIcon.scaleType = ImageView.ScaleType.FIT_CENTER
            b.ivIcon.background = null
            b.ivIcon.clipToOutline = false
            b.tvSub.text = "文件夹"
            b.ivFav.visibility = View.GONE
            b.ivCheck.setImageResource(R.drawable.ic_chevron_right)
            b.ivCheck.imageTintList = ColorStateList.valueOf(ctx.getColor(R.color.text_secondary))
        } else {
            val thumb = ThumbStore.cached(key)
            if (thumb != null) {
                applyThumb(b, thumb, dp(56), dp(36))
            } else {
                applyMovieIcon(b, dp(28))
                b.ivIcon.tag = key
                thumbExecutor.execute {
                    val loaded = ThumbStore.load(key)
                    if (loaded != null) {
                        mainHandler.post {
                            if (b.ivIcon.tag == key) {
                                applyThumb(b, loaded, dp(56), dp(36))
                            }
                        }
                    }
                }
            }
            val parts = ArrayList<String>()
            if (e.size >= 0) parts.add(VideoFiles.formatSize(e.size))
            if (e.lastModified > 0) {
                parts.add(SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.getDefault()).format(Date(e.lastModified)))
            }
            if (e.name.endsWith(".m3u8", ignoreCase = true)) parts.add("HLS")
            if (e.name.endsWith(".mpd", ignoreCase = true)) parts.add("DASH")
            b.tvSub.text = parts.joinToString(" · ")

            b.ivFav.visibility = View.VISIBLE
            val fav = key in favorites
            b.ivFav.setImageResource(if (fav) R.drawable.ic_star else R.drawable.ic_star_border)
            b.ivFav.imageTintList = ColorStateList.valueOf(
                ctx.getColor(if (fav) R.color.accent else R.color.text_secondary)
            )
            b.ivFav.setOnClickListener { onFavoriteClick(e) }

            val isSel = key in selected
            b.ivCheck.setImageResource(if (isSel) R.drawable.ic_check_circle else R.drawable.ic_circle)
            b.ivCheck.imageTintList = ColorStateList.valueOf(
                ctx.getColor(if (isSel) R.color.accent else R.color.text_secondary)
            )
        }
        b.root.setOnClickListener { onClick(e) }
        b.root.setOnLongClickListener {
            onLongClick(e)
            true
        }
    }

    private fun applyThumb(b: ItemEntryBinding, bitmap: Bitmap, w: Int, h: Int) {
        setIconSize(b.ivIcon, w, h)
        b.ivIcon.setImageBitmap(bitmap)
        b.ivIcon.imageTintList = null
        b.ivIcon.scaleType = ImageView.ScaleType.CENTER_CROP
        b.ivIcon.background = roundedBg(Color.parseColor("#FF1F2630"), w * 0.08f)
        b.ivIcon.clipToOutline = true
    }

    private fun applyMovieIcon(b: ItemEntryBinding, size: Int) {
        val ctx = b.root.context
        setIconSize(b.ivIcon, size, size)
        b.ivIcon.setImageResource(R.drawable.ic_movie)
        b.ivIcon.imageTintList = ColorStateList.valueOf(ctx.getColor(R.color.text_secondary))
        b.ivIcon.scaleType = ImageView.ScaleType.FIT_CENTER
        b.ivIcon.background = null
        b.ivIcon.clipToOutline = false
    }

    private fun setIconSize(view: ImageView, w: Int, h: Int) {
        val lp = view.layoutParams
        if (lp is LinearLayout.LayoutParams) {
            if (lp.width != w || lp.height != h) {
                lp.width = w
                lp.height = h
                view.layoutParams = lp
            }
        }
    }
}
