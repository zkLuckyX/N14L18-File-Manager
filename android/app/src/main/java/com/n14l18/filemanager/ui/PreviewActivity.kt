package com.n14l18.filemanager.ui

import android.graphics.BitmapFactory
import android.os.Bundle
import android.view.View
import android.widget.Button
import android.widget.ImageView
import android.widget.ScrollView
import android.widget.TextView
import androidx.appcompat.app.AppCompatActivity
import androidx.lifecycle.lifecycleScope
import com.google.android.material.appbar.MaterialToolbar
import com.n14l18.filemanager.R
import com.n14l18.filemanager.core.PreviewLoader
import com.n14l18.filemanager.core.SafePreview
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File

class PreviewActivity : AppCompatActivity() {

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContentView(R.layout.activity_preview)

        val path = intent.getStringExtra("path") ?: run { finish(); return }
        val file = File(path)

        val toolbar = findViewById<MaterialToolbar>(R.id.toolbar)
        toolbar.title = file.name
        toolbar.setNavigationOnClickListener { finish() }

        val metaView = findViewById<TextView>(R.id.previewMeta)
        val imgView = findViewById<ImageView>(R.id.previewImage)
        val textScroll = findViewById<ScrollView>(R.id.previewTextScroll)
        val textView = findViewById<TextView>(R.id.previewText)
        val noticeView = findViewById<TextView>(R.id.previewNotice)

        findViewById<Button>(R.id.btnOpenExternal).setOnClickListener {
            AndroidHelpers.openExternally(this, file)
        }
        findViewById<Button>(R.id.btnShareExternal).setOnClickListener {
            AndroidHelpers.shareFiles(this, listOf(file))
        }

        lifecycleScope.launch(Dispatchers.IO) {
            val preview = PreviewLoader.load(file)
            val decodedBmp = if (preview is SafePreview.ImageMeta) {
                runCatching {
                    val b = BitmapFactory.Options().apply { inJustDecodeBounds = true }
                    BitmapFactory.decodeFile(file.absolutePath, b)
                    var sample = 1
                    while (b.outWidth / sample > 1600 || b.outHeight / sample > 1600) sample *= 2
                    BitmapFactory.decodeFile(file.absolutePath, BitmapFactory.Options().apply { inSampleSize = sample })
                }.getOrNull()
            } else null

            withContext(Dispatchers.Main) {
                when (preview) {
                    is SafePreview.Text -> {
                        metaView.text = preview.meta + if (preview.truncated) " (showing first 2 MB)" else ""
                        textView.text = preview.content
                        textScroll.visibility = View.VISIBLE
                    }
                    is SafePreview.ImageMeta -> {
                        metaView.text = preview.meta
                        if (decodedBmp != null) {
                            imgView.setImageBitmap(decodedBmp)
                            imgView.visibility = View.VISIBLE
                        } else {
                            noticeView.text = "Could not decode image preview."
                            noticeView.visibility = View.VISIBLE
                        }
                    }
                    is SafePreview.InfoOnly -> {
                        metaView.text = preview.meta
                        noticeView.text = preview.notice
                        noticeView.visibility = View.VISIBLE
                    }
                }
            }
        }
    }
}
