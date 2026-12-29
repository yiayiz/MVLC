package com.fang.multiplay.ui

import android.content.res.ColorStateList
import android.graphics.Bitmap
import android.graphics.Color
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.ImageView
import android.widget.LinearLayout
import androidx.recyclerview.widget.RecyclerView
import com.fang.multiplay.R
import com.fang.multiplay.data.MediaEntry
import com.fang.multiplay.data.MetaStore
import com.fang.multiplay.databinding.ItemEntryBinding
import com.fang.multiplay.databinding.ItemGridEntryBinding
import com.fang.multiplay.source.VideoFiles
import java.text.SimpleDateFormat
import java.util.Date
import java.util.Locale

class EntryAdapter(
    private val onClick: (MediaEntry) -> Unit,
    private val onLongClick: (MediaEntry) -> Unit,
    private val onFavoriteClick: (MediaEntry) -> Unit
) : RecyclerView.Adapter<RecyclerView.ViewHolder>() {

    private var items: List<MediaEntry> = emptyList()
    private var selected: Set<String> = emptySet()
    private var favorites: Set<String> = emptySet()
    private var gridMode: Boolean = true

    fun setViewMode(grid: Boolean) {
        if (gridMode != grid) {
            gridMode = grid
            notifyDataSetChanged()
        }
    }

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

    class ListVH(val binding: ItemEntryBinding) : RecyclerView.ViewHolder(binding.root)
    class GridVH(val binding: ItemGridEntryBinding) : RecyclerView.ViewHolder(binding.root)

    override fun getItemViewType(position: Int): Int = if (gridMode) TYPE_GRID else TYPE_LIST

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): RecyclerView.ViewHolder {
        val inflater = LayoutInflater.from(parent.context)
        return if (viewType == TYPE_GRID) {
            GridVH(ItemGridEntryBinding.inflate(inflater, parent, false))
        } else {
            ListVH(ItemEntryBinding.inflate(inflater, parent, false))
        }
    }

    override fun getItemCount(): Int = items.size

    override fun onBindViewHolder(holder: RecyclerView.ViewHolder, position: Int) {
        val e = items[position]
        if (holder is GridVH) bindGrid(holder, e) else if (holder is ListVH) bindList(holder, e)
        holder.itemView.setOnClickListener { onClick(e) }
        holder.itemView.setOnLongClickListener {
            onLongClick(e)
            true
        }
    }

    private fun keyOf(e: MediaEntry): String = e.uri?.toString() ?: e.path

    private fun durationOf(e: MediaEntry, key: String): Long =
        if (e.durationMs > 0) e.durationMs else MetaStore.duration(key)

    private fun progressOf(e: MediaEntry, key: String): Long =
        if (e.progressMs > 0) e.progressMs else MetaStore.position(key)

    private fun subText(e: MediaEntry, key: String, withDate: Boolean): String {
        val parts = ArrayList<String>()
        val dur = durationOf(e, key)
        if (dur > 0) parts.add(VideoFiles.formatDuration(dur))
        if (e.size >= 0) parts.add(VideoFiles.formatSize(e.size))
        if (withDate && e.lastModified > 0) {
            parts.add(SimpleDateFormat("yyyy-MM-dd HH:mm", Locale.getDefault()).format(Date(e.lastModified)))
        }
        if (e.name.endsWith(".m3u8", ignoreCase = true)) parts.add("HLS")
        if (e.name.endsWith(".mpd", ignoreCase = true)) parts.add("DASH")
        val pos = progressOf(e, key)
        if (dur > 0 && pos > 3000) {
            val pct = ((pos * 100) / dur).toInt().coerceIn(1, 99)
            parts.add("已看 $pct%")
        }
        val plays = MetaStore.plays(key)
        if (plays > 0) parts.add("播放 $plays 次")
        return parts.joinToString(" · ")
    }

    private fun bindList(holder: ListVH, e: MediaEntry) {
        val b = holder.binding
        val ctx = b.root.context
        val density = ctx.resources.displayMetrics.density
        fun dp(v: Int): Int = (v * density + 0.5f).toInt()

        b.tvName.text = e.name
        val key = keyOf(e)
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
            val thumb = ThumbLoader.cached(key)
            if (thumb != null) {
                applyListThumb(b, thumb, dp(56), dp(36), ctx.getColor(R.color.surface_high))
            } else {
                applyMovieIcon(b, dp(28))
                b.ivIcon.tag = key
                ThumbLoader.load(ctx, e, key, allowGenerate = false) { bmp ->
                    if (bmp != null && b.ivIcon.tag == key) {
                        applyListThumb(b, bmp, dp(56), dp(36), ctx.getColor(R.color.surface_high))
                    }
                }
            }
            b.tvSub.text = subText(e, key, withDate = true)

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
    }

    private fun bindGrid(holder: GridVH, e: MediaEntry) {
        val b = holder.binding
        val ctx = b.root.context
        val key = keyOf(e)
        b.tvName.text = e.name
        b.ivThumb.tag = key
        b.ivThumb.setImageDrawable(null)
        b.ivThumb.visibility = View.GONE
        b.ivIcon.visibility = View.VISIBLE
        b.tvDuration.visibility = View.GONE
        b.progressBar.visibility = View.GONE

        if (e.isDirectory) {
            b.ivIcon.setImageResource(R.drawable.ic_folder)
            b.ivIcon.imageTintList = ColorStateList.valueOf(ctx.getColor(R.color.accent))
            b.ivFav.visibility = View.GONE
            b.ivCheck.visibility = View.GONE
            b.tvSub.text = "文件夹"
            return
        }

        b.ivIcon.setImageResource(R.drawable.ic_movie)
        b.ivIcon.imageTintList = ColorStateList.valueOf(ctx.getColor(R.color.text_secondary))
        b.ivFav.visibility = View.VISIBLE
        b.ivCheck.visibility = View.VISIBLE

        val cached = ThumbLoader.cached(key)
        if (cached != null) {
            showGridThumb(b, cached)
        } else {
            ThumbLoader.load(ctx, e, key, allowGenerate = true) { bmp ->
                if (b.ivThumb.tag == key && bmp != null) showGridThumb(b, bmp)
            }
        }

        val dur = durationOf(e, key)
        if (dur > 0) {
            b.tvDuration.text = VideoFiles.formatDuration(dur)
            b.tvDuration.visibility = View.VISIBLE
        }
        val pos = progressOf(e, key)
        if (dur > 0 && pos > 3000) {
            b.progressBar.progress = ((pos * 1000) / dur).toInt().coerceIn(0, 1000)
            b.progressBar.visibility = View.VISIBLE
        }

        val fav = key in favorites
        b.ivFav.setImageResource(if (fav) R.drawable.ic_star else R.drawable.ic_star_border)
        b.ivFav.imageTintList = ColorStateList.valueOf(
            ctx.getColor(if (fav) R.color.accent else Color.WHITE)
        )
        b.ivFav.setOnClickListener { onFavoriteClick(e) }

        val isSel = key in selected
        b.ivCheck.setImageResource(if (isSel) R.drawable.ic_check_circle else R.drawable.ic_circle)
        b.ivCheck.imageTintList = ColorStateList.valueOf(
            ctx.getColor(if (isSel) R.color.accent else Color.WHITE)
        )
        b.tvSub.text = subText(e, key, withDate = false)
    }

    private fun showGridThumb(b: ItemGridEntryBinding, bitmap: Bitmap) {
        b.ivThumb.setImageBitmap(bitmap)
        b.ivThumb.visibility = View.VISIBLE
        b.ivIcon.visibility = View.GONE
    }

    private fun applyListThumb(b: ItemEntryBinding, bitmap: Bitmap, w: Int, h: Int, bg: Int) {
        setIconSize(b.ivIcon, w, h)
        b.ivIcon.setImageBitmap(bitmap)
        b.ivIcon.imageTintList = null
        b.ivIcon.scaleType = ImageView.ScaleType.CENTER_CROP
        b.ivIcon.background = roundedBg(bg, w * 0.08f)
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

    companion object {
        private const val TYPE_LIST = 0
        private const val TYPE_GRID = 1
    }
}
