package com.n14l18.filemanager.adapter

import android.graphics.Color
import android.view.LayoutInflater
import android.view.View
import android.view.ViewGroup
import android.widget.ImageButton
import android.widget.ImageView
import android.widget.TextView
import androidx.core.content.ContextCompat
import androidx.recyclerview.widget.RecyclerView
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.R
import com.n14l18.filemanager.core.AppBrand
import com.n14l18.filemanager.core.FileEntry
import com.n14l18.filemanager.core.ViewMode
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.util.Locale

class FileAdapter(
    private val app: N14L18App,
    private val scope: CoroutineScope,
    private val onClick: (FileEntry) -> Unit,
    private val onLongClick: (FileEntry) -> Unit,
    private val onMoreClick: (FileEntry, View) -> Unit
) : RecyclerView.Adapter<FileAdapter.VH>() {

    var items: List<FileEntry> = emptyList()
    var selectedPaths: Set<String> = emptySet()
    var viewMode: ViewMode = ViewMode.LIST
    var showExtensions: Boolean = true
    var snippets: Map<String, String> = emptyMap()

    class VH(v: View) : RecyclerView.ViewHolder(v) {
        val root: View = v.findViewById(R.id.rowRoot)
        val icon: ImageView = v.findViewById(R.id.itemIcon)
        val name: TextView = v.findViewById(R.id.itemName)
        val meta: TextView = v.findViewById(R.id.itemMeta)
        val check: ImageView = v.findViewById(R.id.itemCheck)
        val more: ImageButton? = v.findViewById(R.id.itemMore)
    }

    override fun getItemViewType(position: Int): Int = if (viewMode == ViewMode.GRID) 1 else 0

    override fun onCreateViewHolder(parent: ViewGroup, viewType: Int): VH {
        val layout = if (viewType == 1) R.layout.item_file_grid else R.layout.item_file_list
        return VH(LayoutInflater.from(parent.context).inflate(layout, parent, false))
    }

    override fun getItemCount(): Int = items.size

    override fun onBindViewHolder(holder: VH, position: Int) {
        val item = items[position]
        val isSelected = item.path in selectedPaths
        val ctx = holder.itemView.context

        holder.name.text = item.displayName(showExtensions)
        val snippet = snippets[item.path]
        holder.meta.text = when {
            snippet != null -> snippet
            item.isDirectory -> item.formattedDate.ifEmpty { "Folder" }
            else -> "${item.formattedSize} • ${item.formattedDate}"
        }

        holder.root.alpha = if (item.isHidden) 0.62f else 1f
        if (isSelected) {
            val isDark = (ctx.resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) == android.content.res.Configuration.UI_MODE_NIGHT_YES
            val accent = AppBrand.accentByName(app.settings.accentName)
            holder.root.setBackgroundColor(Color.parseColor(if (isDark) accent.softDarkHex else accent.softLightHex))
            holder.check.visibility = View.VISIBLE
        } else {
            val bg = if (viewMode == ViewMode.GRID) ContextCompat.getColor(ctx, R.color.bg_surface) else Color.TRANSPARENT
            holder.root.setBackgroundColor(bg)
            holder.check.visibility = View.GONE
        }

        holder.icon.tag = item.path
        holder.icon.setImageResource(iconResFor(item))

        if (item.isImage) {
            val pathSnapshot = item.path
            scope.launch(Dispatchers.IO) {
                val bmp = app.loadThumbnail(File(pathSnapshot), if (viewMode == ViewMode.GRID) 160 else 96)
                if (bmp != null) {
                    withContext(Dispatchers.Main) {
                        if (holder.icon.tag == pathSnapshot) {
                            holder.icon.setImageBitmap(bmp)
                        }
                    }
                }
            }
        }

        holder.root.setOnClickListener { onClick(item) }
        holder.root.setOnLongClickListener { onLongClick(item); true }
        holder.more?.setOnClickListener { onMoreClick(item, it) }
    }

    private fun iconResFor(item: FileEntry): Int {
        if (item.isDirectory) return R.drawable.ic_folder
        val ext = item.extension.lowercase(Locale.ROOT)
        return when {
            ext == "apk" -> R.drawable.ic_apk
            ext in AppBrand.IMAGE_EXTENSIONS -> R.drawable.ic_image
            ext in AppBrand.AUDIO_EXTENSIONS -> R.drawable.ic_audio
            ext in AppBrand.VIDEO_EXTENSIONS -> R.drawable.ic_video
            ext in setOf("zip", "7z", "rar", "tar", "gz") -> R.drawable.ic_archive
            ext in setOf("kt", "java", "cs", "js", "ts", "py", "json", "xml", "html", "css", "sql", "c", "cpp", "sh") -> R.drawable.ic_code
            else -> R.drawable.ic_file
        }
    }
}
