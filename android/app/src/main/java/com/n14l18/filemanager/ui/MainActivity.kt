package com.n14l18.filemanager.ui

import android.Manifest
import android.content.Intent
import android.content.pm.PackageManager
import android.graphics.Color
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.os.Environment
import android.os.StatFs
import android.provider.Settings
import android.view.Gravity
import android.view.View
import android.view.inputmethod.EditorInfo
import android.widget.*
import androidx.activity.OnBackPressedCallback
import androidx.activity.result.contract.ActivityResultContracts
import androidx.appcompat.app.AlertDialog
import androidx.appcompat.app.AppCompatActivity
import androidx.appcompat.widget.PopupMenu
import androidx.core.content.ContextCompat
import androidx.core.view.GravityCompat
import androidx.drawerlayout.widget.DrawerLayout
import androidx.lifecycle.lifecycleScope
import androidx.recyclerview.widget.GridLayoutManager
import androidx.recyclerview.widget.LinearLayoutManager
import androidx.recyclerview.widget.RecyclerView
import androidx.swiperefreshlayout.widget.SwipeRefreshLayout
import com.google.android.material.appbar.MaterialToolbar
import com.n14l18.filemanager.N14L18App
import com.n14l18.filemanager.R
import com.n14l18.filemanager.adapter.FileAdapter
import com.n14l18.filemanager.core.*
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import java.io.File
import java.util.Locale
import java.util.concurrent.atomic.AtomicBoolean

class MainActivity : AppCompatActivity() {

    private lateinit var app: N14L18App
    private lateinit var drawer: DrawerLayout
    private lateinit var toolbar: MaterialToolbar
    private lateinit var tabsContainer: LinearLayout
    private lateinit var breadcrumbsContainer: LinearLayout
    private lateinit var homeView: ScrollView
    private lateinit var homeContainer: LinearLayout
    private lateinit var swipeRefresh: SwipeRefreshLayout
    private lateinit var recycler: RecyclerView
    private lateinit var stateView: LinearLayout
    private lateinit var stateIcon: ImageView
    private lateinit var stateTitle: TextView
    private lateinit var stateMessage: TextView
    private lateinit var loadingSpinner: ProgressBar
    private lateinit var statusText: TextView
    private lateinit var itemCountText: TextView
    private lateinit var permissionBanner: LinearLayout
    private lateinit var searchPanel: LinearLayout
    private lateinit var searchInput: EditText
    private lateinit var searchExtInput: EditText
    private lateinit var chkSearchHidden: CheckBox
    private lateinit var chkSearchContent: CheckBox
    private lateinit var chkFilesOnly: CheckBox
    private lateinit var searchStatusText: TextView
    private lateinit var operationBar: LinearLayout
    private lateinit var operationLabel: TextView
    private lateinit var operationProgress: ProgressBar
    private lateinit var clipboardBar: LinearLayout
    private lateinit var clipboardLabel: TextView
    private lateinit var selectionBar: LinearLayout
    private lateinit var drawerContainer: LinearLayout

    private lateinit var adapter: FileAdapter
    private val tabs = mutableListOf<TabState>()
    private var activeTabIndex = 0
    private val selectedPaths = mutableSetOf<String>()
    private var currentItems: List<FileEntry> = emptyList()
    private var isSearchActive = false
    private var activeCancelFlag: AtomicBoolean? = null
    private var searchCancelFlag: AtomicBoolean? = null

    private val storageRoot: String
        get() = Environment.getExternalStorageDirectory().absolutePath

    private val activeTab: TabState get() = tabs[activeTabIndex.coerceIn(0, tabs.lastIndex)]

    private val toolsLauncher = registerForActivityResult(ActivityResultContracts.StartActivityForResult()) { res ->
        if (res.resultCode == RESULT_OK) {
            res.data?.getStringExtra("navigatePath")?.let { navigateTo(it) }
        } else {
            refreshCurrent()
        }
    }

    private val legacyPermLauncher = registerForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        updatePermissionBanner()
        refreshCurrent()
    }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        app = application as N14L18App
        setContentView(R.layout.activity_main)

        bindViews()
        setupToolbarAndActions()
        setupRecycler()
        setupBackNavigation()

        tabs.add(TabState(AppBrand.HOME_URI))
        updatePermissionBanner()
        rebuildDrawer()
        renderTabs()
        navigateTo(AppBrand.HOME_URI, recordHistory = false)
    }

    override fun onResume() {
        super.onResume()
        updatePermissionBanner()
        adapter.showExtensions = app.settings.showFileExtensions
        if (adapter.viewMode != app.settings.viewMode) {
            applyViewMode(app.settings.viewMode)
        }
        updateClipboardBar()
        rebuildDrawer()
        if (activeTab.currentPath == AppBrand.HOME_URI) renderHome() else refreshCurrent()
    }

    override fun onDestroy() {
        activeCancelFlag?.set(true)
        searchCancelFlag?.set(true)
        super.onDestroy()
    }

    private fun bindViews() {
        drawer = findViewById(R.id.drawerLayout)
        toolbar = findViewById(R.id.toolbar)
        tabsContainer = findViewById(R.id.tabsContainer)
        breadcrumbsContainer = findViewById(R.id.breadcrumbsContainer)
        homeView = findViewById(R.id.homeView)
        homeContainer = findViewById(R.id.homeContainer)
        swipeRefresh = findViewById(R.id.swipeRefresh)
        recycler = findViewById(R.id.fileRecycler)
        stateView = findViewById(R.id.stateView)
        stateIcon = findViewById(R.id.stateIcon)
        stateTitle = findViewById(R.id.stateTitle)
        stateMessage = findViewById(R.id.stateMessage)
        loadingSpinner = findViewById(R.id.loadingSpinner)
        statusText = findViewById(R.id.statusText)
        itemCountText = findViewById(R.id.itemCountText)
        permissionBanner = findViewById(R.id.permissionBanner)
        searchPanel = findViewById(R.id.searchPanel)
        searchInput = findViewById(R.id.searchInput)
        searchExtInput = findViewById(R.id.searchExtInput)
        chkSearchHidden = findViewById(R.id.chkSearchHidden)
        chkSearchContent = findViewById(R.id.chkSearchContent)
        chkFilesOnly = findViewById(R.id.chkFilesOnly)
        searchStatusText = findViewById(R.id.searchStatusText)
        operationBar = findViewById(R.id.operationBar)
        operationLabel = findViewById(R.id.operationLabel)
        operationProgress = findViewById(R.id.operationProgress)
        clipboardBar = findViewById(R.id.clipboardBar)
        clipboardLabel = findViewById(R.id.clipboardLabel)
        selectionBar = findViewById(R.id.selectionBar)
        drawerContainer = findViewById(R.id.drawerContainer)
    }

    private fun setupToolbarAndActions() {
        toolbar.setNavigationOnClickListener { drawer.openDrawer(GravityCompat.START) }
        toolbar.setOnMenuItemClickListener { item ->
            when (item.itemId) {
                R.id.action_search -> toggleSearchPanel()
                R.id.action_view_mode -> {
                    val next = if (app.settings.viewMode == ViewMode.LIST) ViewMode.GRID else ViewMode.LIST
                    app.settings.viewMode = next
                    app.settingsStore.save(app.settings)
                    applyViewMode(next)
                }
                R.id.action_new_folder -> promptNewItem(isFolder = true)
                R.id.action_new_file -> promptNewItem(isFolder = false)
                R.id.action_sort -> showSortDialog()
                R.id.action_undo -> performUndo()
                R.id.action_pin_folder -> pinCurrentFolder()
                R.id.action_select_all -> selectAll()
                R.id.action_duplicate_finder -> openTool("duplicates")
                R.id.action_folder_size -> openTool("size")
                R.id.action_trash -> startActivity(Intent(this, TrashActivity::class.java))
                R.id.action_settings -> startActivity(Intent(this, SettingsActivity::class.java))
                R.id.action_help -> startActivity(Intent(this, HelpAboutActivity::class.java).putExtra("mode", "help"))
                R.id.action_about -> startActivity(Intent(this, HelpAboutActivity::class.java).putExtra("mode", "about"))
            }
            true
        }

        findViewById<ImageButton>(R.id.btnNewTab).setOnClickListener {
            tabs.add(TabState(AppBrand.HOME_URI))
            activeTabIndex = tabs.lastIndex
            clearSelection()
            renderTabs()
            navigateTo(AppBrand.HOME_URI, recordHistory = false)
        }
        findViewById<ImageButton>(R.id.btnUpFolder).setOnClickListener { goUp() }
        findViewById<ImageButton>(R.id.btnEditPath).setOnClickListener { promptGoToPath() }
        findViewById<Button>(R.id.btnGrantPermission).setOnClickListener { requestStorageAccess() }

        searchInput.setOnEditorActionListener { _, actionId, _ ->
            if (actionId == EditorInfo.IME_ACTION_SEARCH) { runSearch(); true } else false
        }
        findViewById<Button>(R.id.btnRunSearch).setOnClickListener { runSearch() }
        findViewById<ImageButton>(R.id.btnCloseSearch).setOnClickListener {
            searchCancelFlag?.set(true)
            isSearchActive = false
            searchPanel.visibility = View.GONE
            searchStatusText.visibility = View.GONE
            adapter.snippets = emptyMap()
            refreshCurrent()
        }

        findViewById<Button>(R.id.btnCancelOp).setOnClickListener { activeCancelFlag?.set(true) }
        findViewById<Button>(R.id.btnPasteHere).setOnClickListener { pasteClipboardHere() }
        findViewById<ImageButton>(R.id.btnClearClipboard).setOnClickListener {
            app.clipboardPaths = emptyList()
            updateClipboardBar()
        }

        findViewById<ImageButton>(R.id.selCopy).setOnClickListener { stageClipboard(isCut = false) }
        findViewById<ImageButton>(R.id.selCut).setOnClickListener { stageClipboard(isCut = true) }
        findViewById<ImageButton>(R.id.selRename).setOnClickListener {
            val sel = currentItems.filter { it.path in selectedPaths }
            if (sel.size == 1) promptRename(sel.first())
            else if (sel.size > 1) showBatchRenameDialog(sel)
        }
        findViewById<ImageButton>(R.id.selShare).setOnClickListener {
            AndroidHelpers.shareFiles(this, selectedPaths.map { File(it) })
        }
        findViewById<ImageButton>(R.id.selZip).setOnClickListener {
            promptCreateZip(selectedPaths.map { File(it) })
        }
        findViewById<ImageButton>(R.id.selTrash).setOnClickListener {
            confirmTrashOrDelete(selectedPaths.map { File(it) }, permanent = false)
        }
        findViewById<ImageButton>(R.id.selMore).setOnClickListener { showSelectionOverflow(it) }

        swipeRefresh.setOnRefreshListener { refreshCurrent() }
    }

    private fun setupRecycler() {
        adapter = FileAdapter(
            app = app,
            scope = lifecycleScope,
            onClick = { entry ->
                if (selectedPaths.isNotEmpty()) toggleSelection(entry)
                else openEntry(entry)
            },
            onLongClick = { entry -> toggleSelection(entry) },
            onMoreClick = { entry, anchor -> showItemMenu(entry, anchor) }
        )
        applyViewMode(app.settings.viewMode)
        recycler.adapter = adapter
    }

    private fun setupBackNavigation() {
        onBackPressedDispatcher.addCallback(this, object : OnBackPressedCallback(true) {
            override fun handleOnBackPressed() {
                when {
                    drawer.isDrawerOpen(GravityCompat.START) -> drawer.closeDrawer(GravityCompat.START)
                    selectedPaths.isNotEmpty() -> clearSelection()
                    isSearchActive -> {
                        searchCancelFlag?.set(true)
                        isSearchActive = false
                        searchPanel.visibility = View.GONE
                        adapter.snippets = emptyMap()
                        refreshCurrent()
                    }
                    activeTab.backStack.isNotEmpty() -> {
                        val prev = activeTab.backStack.removeLast()
                        activeTab.forwardStack.addLast(activeTab.currentPath)
                        navigateTo(prev, recordHistory = false)
                    }
                    else -> { isEnabled = false; onBackPressedDispatcher.onBackPressed() }
                }
            }
        })
    }

    private fun applyViewMode(mode: ViewMode) {
        adapter.viewMode = mode
        recycler.layoutManager = if (mode == ViewMode.GRID) GridLayoutManager(this, 3) else LinearLayoutManager(this)
        recycler.adapter = adapter
        toolbar.menu.findItem(R.id.action_view_mode)?.setIcon(
            if (mode == ViewMode.GRID) R.drawable.ic_view_list else R.drawable.ic_view_grid
        )
    }

    private fun hasFullStorageAccess(): Boolean =
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            Environment.isExternalStorageManager()
        } else {
            ContextCompat.checkSelfPermission(this, Manifest.permission.READ_EXTERNAL_STORAGE) == PackageManager.PERMISSION_GRANTED
        }

    private fun updatePermissionBanner() {
        permissionBanner.visibility = if (hasFullStorageAccess()) View.GONE else View.VISIBLE
    }

    private fun requestStorageAccess() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
            runCatching {
                startActivity(Intent(Settings.ACTION_MANAGE_APP_ALL_FILES_ACCESS_PERMISSION, Uri.parse("package:$packageName")))
            }.onFailure {
                startActivity(Intent(Settings.ACTION_MANAGE_ALL_FILES_ACCESS_PERMISSION))
            }
        } else {
            legacyPermLauncher.launch(arrayOf(Manifest.permission.READ_EXTERNAL_STORAGE, Manifest.permission.WRITE_EXTERNAL_STORAGE))
        }
    }

    private fun navigateTo(path: String, recordHistory: Boolean = true) {
        searchCancelFlag?.set(true)
        isSearchActive = false
        searchPanel.visibility = View.GONE
        adapter.snippets = emptyMap()
        clearSelection()

        val target = path.ifBlank { AppBrand.HOME_URI }
        if (recordHistory && activeTab.currentPath != target) {
            activeTab.backStack.addLast(activeTab.currentPath)
            activeTab.forwardStack.clear()
        }
        activeTab.currentPath = target
        toolbar.subtitle = if (target == AppBrand.HOME_URI) "Home" else activeTab.title
        renderTabs()
        renderBreadcrumbs()

        if (target == AppBrand.HOME_URI) {
            swipeRefresh.visibility = View.GONE
            stateView.visibility = View.GONE
            loadingSpinner.visibility = View.GONE
            homeView.visibility = View.VISIBLE
            itemCountText.text = ""
            statusText.text = "Offline • Ready"
            renderHome()
            return
        }

        homeView.visibility = View.GONE
        swipeRefresh.visibility = View.VISIBLE
        if (app.settings.trackRecentFolders) app.recent.record(target)
        loadDirectory(target)
    }

    private fun refreshCurrent() {
        if (activeTab.currentPath == AppBrand.HOME_URI) {
            renderHome()
            swipeRefresh.isRefreshing = false
        } else if (isSearchActive) {
            runSearch()
            swipeRefresh.isRefreshing = false
        } else {
            loadDirectory(activeTab.currentPath)
        }
    }

    private fun loadDirectory(path: String) {
        loadingSpinner.visibility = View.VISIBLE
        stateView.visibility = View.GONE

        lifecycleScope.launch(Dispatchers.IO) {
            val dir = File(path)
            val result: Pair<List<FileEntry>?, String?> = when {
                !dir.exists() -> null to "Folder not found or unavailable."
                !dir.isDirectory -> null to "Not a directory."
                else -> {
                    val files = dir.listFiles()
                    if (files == null) {
                        null to "Access denied. Check storage permissions."
                    } else {
                        val list = files.map { FileEntry.fromFile(it) }
                            .filter { app.settings.showHiddenFiles || !it.isHidden }
                        sortEntries(list) to null
                    }
                }
            }

            withContext(Dispatchers.Main) {
                loadingSpinner.visibility = View.GONE
                swipeRefresh.isRefreshing = false
                val (entries, error) = result
                if (error != null) {
                    currentItems = emptyList()
                    adapter.items = emptyList()
                    adapter.notifyDataSetChanged()
                    stateIcon.setImageResource(R.drawable.ic_warning)
                    stateTitle.text = "Cannot Open Folder"
                    stateMessage.text = error
                    stateView.visibility = View.VISIBLE
                    itemCountText.text = "0 items"
                } else {
                    currentItems = entries ?: emptyList()
                    adapter.items = currentItems
                    adapter.showExtensions = app.settings.showFileExtensions
                    adapter.selectedPaths = selectedPaths
                    adapter.notifyDataSetChanged()
                    if (currentItems.isEmpty()) {
                        stateIcon.setImageResource(R.drawable.ic_folder)
                        stateTitle.text = "This folder is empty"
                        stateMessage.text = "Tap the menu to create a folder or file, or paste items here."
                        stateView.visibility = View.VISIBLE
                    } else {
                        stateView.visibility = View.GONE
                    }
                    itemCountText.text = "${currentItems.size} items"
                    statusText.text = path
                }
            }
        }
    }

    private fun sortEntries(input: List<FileEntry>): List<FileEntry> {
        val base: Comparator<FileEntry> = when (app.settings.sortColumn) {
            SortColumn.NAME -> compareBy(String.CASE_INSENSITIVE_ORDER) { it.name }
            SortColumn.TYPE -> compareBy(String.CASE_INSENSITIVE_ORDER) { it.typeLabel }
            SortColumn.SIZE -> compareBy { if (it.isDirectory) -1L else it.size }
            SortColumn.DATE -> compareBy { it.lastModified }
        }
        val ordered = if (app.settings.sortOrder == SortOrder.DESC) base.reversed() else base
        val finalCmp = if (app.settings.foldersFirst) {
            compareByDescending<FileEntry> { it.isDirectory }.then(ordered).thenBy(String.CASE_INSENSITIVE_ORDER) { it.name }
        } else {
            ordered.thenBy(String.CASE_INSENSITIVE_ORDER) { it.name }
        }
        return input.sortedWith(finalCmp)
    }

    private fun renderTabs() {
        tabsContainer.removeAllViews()
        val accent = AppBrand.accentByName(app.settings.accentName)
        val isDark = (resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) == android.content.res.Configuration.UI_MODE_NIGHT_YES

        tabs.forEachIndexed { idx, tab ->
            val selected = idx == activeTabIndex
            val chip = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(24, 8, 12, 8)
                setBackgroundColor(if (selected) Color.parseColor(if (isDark) accent.softDarkHex else accent.softLightHex) else Color.TRANSPARENT)
                layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.WRAP_CONTENT, LinearLayout.LayoutParams.MATCH_PARENT).apply { rightMargin = 6 }
                setOnClickListener {
                    if (activeTabIndex != idx) {
                        activeTabIndex = idx
                        clearSelection()
                        navigateTo(activeTab.currentPath, recordHistory = false)
                    }
                }
            }
            chip.addView(TextView(this).apply {
                text = tab.title.take(18)
                textSize = 12.5f
                setTextColor(ContextCompat.getColor(this@MainActivity, if (selected) R.color.text_primary else R.color.text_secondary))
            })
            if (tabs.size > 1) {
                chip.addView(ImageButton(this).apply {
                    setImageResource(R.drawable.ic_close)
                    background = null
                    setPadding(12, 4, 4, 4)
                    contentDescription = "Close tab"
                    setOnClickListener {
                        tabs.removeAt(idx)
                        if (activeTabIndex >= tabs.size) activeTabIndex = tabs.lastIndex
                        navigateTo(activeTab.currentPath, recordHistory = false)
                    }
                })
            }
            tabsContainer.addView(chip)
        }
    }

    private fun renderBreadcrumbs() {
        breadcrumbsContainer.removeAllViews()
        val crumbs = PathValidator.buildBreadcrumbs(activeTab.currentPath, storageRoot)
        crumbs.forEach { crumb ->
            breadcrumbsContainer.addView(TextView(this).apply {
                text = crumb.label
                textSize = 12.5f
                setPadding(14, 10, 14, 10)
                setTextColor(ContextCompat.getColor(this@MainActivity, if (crumb.isLast) R.color.text_primary else R.color.text_secondary))
                setOnClickListener { navigateTo(crumb.targetPath) }
            })
            if (!crumb.isLast) {
                breadcrumbsContainer.addView(ImageView(this).apply {
                    setImageResource(R.drawable.ic_chevron_right)
                    layoutParams = LinearLayout.LayoutParams(28, 28)
                })
            }
        }
    }

    private fun renderHome() {
        homeContainer.removeAllViews()

        // Storage card
        val stat = runCatching { StatFs(storageRoot) }.getOrNull()
        val total = stat?.totalBytes ?: 0L
        val free = stat?.availableBytes ?: 0L
        val used = (total - free).coerceAtLeast(0L)
        val pct = if (total > 0) (used.toDouble() / total * 100).toInt() else 0

        val card = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            setBackgroundColor(ContextCompat.getColor(this@MainActivity, R.color.bg_surface))
            setPadding(36, 30, 36, 30)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = 24 }
            setOnClickListener { navigateTo(storageRoot) }
        }
        card.addView(TextView(this).apply {
            text = "Internal Storage"
            textSize = 16f
            setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_primary))
        })
        card.addView(ProgressBar(this, null, android.R.attr.progressBarStyleHorizontal).apply {
            max = 100; progress = pct
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, 16).apply { topMargin = 14; bottomMargin = 10 }
        })
        card.addView(TextView(this).apply {
            text = "${ByteSizeFormatter.format(free)} free of ${ByteSizeFormatter.format(total)} ($pct% used)"
            textSize = 12.5f
            setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_secondary))
        })
        homeContainer.addView(card)

        // Quick Access folders
        addHomeSection("Quick Access")
        val quickFolders = listOf(
            "Downloads" to File(storageRoot, Environment.DIRECTORY_DOWNLOADS).absolutePath,
            "Documents" to File(storageRoot, Environment.DIRECTORY_DOCUMENTS).absolutePath,
            "Pictures" to File(storageRoot, Environment.DIRECTORY_PICTURES).absolutePath,
            "DCIM" to File(storageRoot, Environment.DIRECTORY_DCIM).absolutePath,
            "Music" to File(storageRoot, Environment.DIRECTORY_MUSIC).absolutePath,
            "Movies" to File(storageRoot, Environment.DIRECTORY_MOVIES).absolutePath
        )
        quickFolders.forEach { (label, path) ->
            addHomeRow(label, path, R.drawable.ic_folder) { navigateTo(path) }
        }

        // Bookmarks
        val bm = app.bookmarks.load()
        if (bm.isNotEmpty()) {
            addHomeSection("Bookmarks")
            bm.forEach { b ->
                addHomeRow(b.label + if (!b.isAvailable) " (Unavailable)" else "", b.path, R.drawable.ic_pin,
                    onLongClick = { showBookmarkOptions(b) },
                    onClick = { navigateTo(b.path) })
            }
        }

        // Tools
        addHomeSection("Tools & Trash")
        addHomeRow("N14L18 Trash", "${app.trash.list().size} item(s)", R.drawable.ic_trash) { startActivity(Intent(this, TrashActivity::class.java)) }
        addHomeRow("Duplicate File Finder", "Size + SHA-256 hash check", R.drawable.ic_tools) { openTool("duplicates") }
        addHomeRow("Folder Size Analyser", "Find largest subfolders", R.drawable.ic_storage) { openTool("size") }

        // Recent
        val recents = app.recent.load().take(6)
        if (recents.isNotEmpty()) {
            addHomeSection("Recent Folders")
            recents.forEach { p -> addHomeRow(File(p).name.ifEmpty { p }, p, R.drawable.ic_folder) { navigateTo(p) } }
        }
    }

    private fun addHomeSection(title: String) {
        homeContainer.addView(TextView(this).apply {
            text = title
            textSize = 13f
            setTextColor(ContextCompat.getColor(this@MainActivity, R.color.accent_default))
            setPadding(8, 22, 8, 8)
        })
    }

    private fun addHomeRow(title: String, subtitle: String, iconRes: Int, onLongClick: (() -> Unit)? = null, onClick: () -> Unit) {
        val row = LinearLayout(this).apply {
            orientation = LinearLayout.HORIZONTAL
            gravity = Gravity.CENTER_VERTICAL
            setBackgroundColor(ContextCompat.getColor(this@MainActivity, R.color.bg_surface))
            setPadding(28, 22, 28, 22)
            layoutParams = LinearLayout.LayoutParams(LinearLayout.LayoutParams.MATCH_PARENT, LinearLayout.LayoutParams.WRAP_CONTENT).apply { bottomMargin = 6 }
            setOnClickListener { onClick() }
            if (onLongClick != null) setOnLongClickListener { onLongClick(); true }
        }
        row.addView(ImageView(this).apply {
            setImageResource(iconRes)
            layoutParams = LinearLayout.LayoutParams(54, 54).apply { rightMargin = 26 }
        })
        val texts = LinearLayout(this).apply {
            orientation = LinearLayout.VERTICAL
            layoutParams = LinearLayout.LayoutParams(0, LinearLayout.LayoutParams.WRAP_CONTENT, 1f)
        }
        texts.addView(TextView(this).apply { text = title; textSize = 14.5f; setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_primary)) })
        texts.addView(TextView(this).apply { text = subtitle; textSize = 11.5f; maxLines = 1; setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_secondary)) })
        row.addView(texts)
        homeContainer.addView(row)
    }

    private fun rebuildDrawer() {
        drawerContainer.removeAllViews()
        fun addItem(label: String, icon: Int, onClick: () -> Unit) {
            val row = LinearLayout(this).apply {
                orientation = LinearLayout.HORIZONTAL
                gravity = Gravity.CENTER_VERTICAL
                setPadding(24, 24, 24, 24)
                setOnClickListener { drawer.closeDrawer(GravityCompat.START); onClick() }
            }
            row.addView(ImageView(this).apply {
                setImageResource(icon)
                layoutParams = LinearLayout.LayoutParams(48, 48).apply { rightMargin = 28 }
            })
            row.addView(TextView(this).apply {
                text = label; textSize = 14.5f
                setTextColor(ContextCompat.getColor(this@MainActivity, R.color.text_primary))
            })
            drawerContainer.addView(row)
        }
        addItem("Home", R.drawable.ic_home) { navigateTo(AppBrand.HOME_URI) }
        addItem("Internal Storage", R.drawable.ic_storage) { navigateTo(storageRoot) }
        addItem("Downloads", R.drawable.ic_folder) { navigateTo(File(storageRoot, Environment.DIRECTORY_DOWNLOADS).absolutePath) }
        addItem("Documents", R.drawable.ic_folder) { navigateTo(File(storageRoot, Environment.DIRECTORY_DOCUMENTS).absolutePath) }
        addItem("Pictures", R.drawable.ic_image) { navigateTo(File(storageRoot, Environment.DIRECTORY_PICTURES).absolutePath) }
        addItem("Music", R.drawable.ic_audio) { navigateTo(File(storageRoot, Environment.DIRECTORY_MUSIC).absolutePath) }
        addItem("Movies", R.drawable.ic_video) { navigateTo(File(storageRoot, Environment.DIRECTORY_MOVIES).absolutePath) }
        val bm = app.bookmarks.load()
        bm.forEach { b -> addItem("★ ${b.label}", R.drawable.ic_pin) { navigateTo(b.path) } }
        addItem("N14L18 Trash", R.drawable.ic_trash) { startActivity(Intent(this, TrashActivity::class.java)) }
        addItem("Duplicate Finder", R.drawable.ic_tools) { openTool("duplicates") }
        addItem("Folder Size Analyser", R.drawable.ic_storage) { openTool("size") }
        addItem("Settings", R.drawable.ic_settings) { startActivity(Intent(this, SettingsActivity::class.java)) }
        addItem("Help & Guide", R.drawable.ic_help) { startActivity(Intent(this, HelpAboutActivity::class.java).putExtra("mode", "help")) }
        addItem("About N14L18", R.drawable.ic_info) { startActivity(Intent(this, HelpAboutActivity::class.java).putExtra("mode", "about")) }
    }

    private fun openEntry(entry: FileEntry) {
        if (entry.isDirectory) {
            navigateTo(entry.path)
        } else if (entry.isZip) {
            AlertDialog.Builder(this)
                .setTitle(entry.name)
                .setItems(arrayOf("Extract Here", "Inspect Contents", "Open with App")) { _, which ->
                    when (which) {
                        0 -> extractZip(File(entry.path))
                        1 -> inspectZip(File(entry.path))
                        2 -> AndroidHelpers.openExternally(this, File(entry.path))
                    }
                }.show()
        } else {
            startActivity(Intent(this, PreviewActivity::class.java).putExtra("path", entry.path))
        }
    }

    private fun showItemMenu(entry: FileEntry, anchor: View) {
        val pm = PopupMenu(this, anchor)
        pm.menu.add("Open")
        if (entry.isDirectory) pm.menu.add("Open in New Tab")
        if (entry.isZip) pm.menu.add("Extract ZIP Here")
        pm.menu.add("Copy")
        pm.menu.add("Cut / Move")
        pm.menu.add("Rename")
        pm.menu.add("Compress to ZIP")
        if (!entry.isDirectory) pm.menu.add("Share")
        if (entry.isDirectory) pm.menu.add("Pin Bookmark")
        pm.menu.add("Copy Full Path")
        pm.menu.add("Properties")
        pm.menu.add("Move to Trash")
        pm.menu.add("Delete Permanently")

        pm.setOnMenuItemClickListener { item ->
            val f = File(entry.path)
            when (item.title) {
                "Open" -> openEntry(entry)
                "Open in New Tab" -> {
                    tabs.add(TabState(entry.path))
                    activeTabIndex = tabs.lastIndex
                    navigateTo(entry.path, recordHistory = false)
                }
                "Extract ZIP Here" -> extractZip(f)
                "Copy" -> { app.clipboardPaths = listOf(entry.path); app.clipboardIsCut = false; updateClipboardBar() }
                "Cut / Move" -> { app.clipboardPaths = listOf(entry.path); app.clipboardIsCut = true; updateClipboardBar() }
                "Rename" -> promptRename(entry)
                "Compress to ZIP" -> promptCreateZip(listOf(f))
                "Share" -> AndroidHelpers.shareFiles(this, listOf(f))
                "Pin Bookmark" -> { app.bookmarks.add(entry.path); rebuildDrawer(); Toast.makeText(this, "Pinned!", Toast.LENGTH_SHORT).show() }
                "Copy Full Path" -> AndroidHelpers.copyText(this, "Path", entry.path)
                "Properties" -> AndroidHelpers.showProperties(this, app, lifecycleScope, f)
                "Move to Trash" -> confirmTrashOrDelete(listOf(f), permanent = false)
                "Delete Permanently" -> confirmTrashOrDelete(listOf(f), permanent = true)
            }
            true
        }
        pm.show()
    }

    private fun toggleSelection(entry: FileEntry) {
        if (entry.path in selectedPaths) selectedPaths.remove(entry.path) else selectedPaths.add(entry.path)
        adapter.selectedPaths = selectedPaths
        adapter.notifyDataSetChanged()
        updateSelectionUi()
    }

    private fun selectAll() {
        selectedPaths.clear()
        currentItems.forEach { selectedPaths.add(it.path) }
        adapter.selectedPaths = selectedPaths
        adapter.notifyDataSetChanged()
        updateSelectionUi()
    }

    private fun clearSelection() {
        selectedPaths.clear()
        if (::adapter.isInitialized) {
            adapter.selectedPaths = emptySet()
            adapter.notifyDataSetChanged()
        }
        updateSelectionUi()
    }

    private fun updateSelectionUi() {
        val count = selectedPaths.size
        selectionBar.visibility = if (count > 0) View.VISIBLE else View.GONE
        if (count > 0) {
            val total = currentItems.filter { it.path in selectedPaths && !it.isDirectory }.sumOf { it.size }
            statusText.text = if (total > 0) "$count selected (${ByteSizeFormatter.format(total)})" else "$count selected"
        } else {
            statusText.text = if (activeTab.currentPath == AppBrand.HOME_URI) "Offline • Ready" else activeTab.currentPath
        }
    }

    private fun stageClipboard(isCut: Boolean) {
        if (selectedPaths.isEmpty()) return
        app.clipboardPaths = selectedPaths.toList()
        app.clipboardIsCut = isCut
        clearSelection()
        updateClipboardBar()
    }

    private fun updateClipboardBar() {
        val count = app.clipboardPaths.size
        clipboardBar.visibility = if (count > 0 && activeTab.currentPath != AppBrand.HOME_URI) View.VISIBLE else View.GONE
        if (count > 0) {
            clipboardLabel.text = "${if (app.clipboardIsCut) "Move" else "Copy"} $count item(s) ready"
        }
    }

    private fun pasteClipboardHere() {
        val destPath = activeTab.currentPath
        if (destPath == AppBrand.HOME_URI || app.clipboardPaths.isEmpty()) return
        val sources = app.clipboardPaths.map { File(it) }
        val isMove = app.clipboardIsCut
        app.clipboardPaths = emptyList()
        updateClipboardBar()
        runBackgroundTransfer(sources, File(destPath), isMove)
    }

    private fun runBackgroundTransfer(sources: List<File>, destDir: File, isMove: Boolean) {
        val cancel = AtomicBoolean(false)
        activeCancelFlag = cancel
        operationBar.visibility = View.VISIBLE
        operationProgress.progress = 0
        operationLabel.text = "${if (isMove) "Moving" else "Copying"} ${sources.size} item(s)..."

        lifecycleScope.launch(Dispatchers.IO) {
            val res = app.fileOps.copyOrMove(
                sources = sources,
                destDir = destDir,
                isMove = isMove,
                followSymlinks = app.settings.followSymlinks,
                cancelled = cancel,
                conflictResolver = { req -> AndroidHelpers.promptConflictSync(this@MainActivity, req) },
                onProgress = { name, done, total ->
                    val pct = if (total > 0) ((done.toDouble() / total) * 100).toInt().coerceIn(0, 99) else 0
                    runOnUiThread {
                        operationProgress.progress = pct
                        operationLabel.text = "${if (isMove) "Moving" else "Copying"}: $name ($pct%)"
                    }
                }
            )
            if (isMove && res.movedPairs.isNotEmpty()) {
                app.undo.record(UndoRecord(UndoKind.MOVE, "Move ${res.movedPairs.size} item(s)", res.movedPairs))
            }
            withContext(Dispatchers.Main) {
                operationBar.visibility = View.GONE
                Toast.makeText(this@MainActivity, res.summary, Toast.LENGTH_LONG).show()
                if (res.errors.isNotEmpty()) {
                    showErrorDialog("Operation Errors", res.errors.joinToString("\n") { "${File(it.path).name}: ${it.message}" })
                }
                refreshCurrent()
            }
        }
    }

    private fun confirmTrashOrDelete(files: List<File>, permanent: Boolean) {
        if (files.isEmpty()) return
        val needsPrompt = if (permanent) app.settings.confirmPermanentDelete else app.settings.confirmTrashDelete
        val execute = {
            if (permanent) {
                val res = app.fileOps.permanentDelete(files)
                Toast.makeText(this, res.summary, Toast.LENGTH_SHORT).show()
            } else {
                val res = app.trash.moveToTrash(files)
                if (res.movedPairs.isNotEmpty()) {
                    app.undo.record(UndoRecord(UndoKind.TRASH, "Delete ${res.movedPairs.size} item(s) to Trash", res.movedPairs))
                }
                Toast.makeText(this, res.summary, Toast.LENGTH_SHORT).show()
            }
            clearSelection()
            refreshCurrent()
        }
        if (!needsPrompt) { execute(); return }
        AlertDialog.Builder(this)
            .setTitle(if (permanent) "Permanently delete ${files.size} item(s)?" else "Move ${files.size} item(s) to Trash?")
            .setMessage(if (permanent) "This bypasses N14L18 Trash and CANNOT be undone." else "You can restore these items from N14L18 Trash.")
            .setPositiveButton(if (permanent) "Delete Forever" else "Move to Trash") { _, _ -> execute() }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun promptNewItem(isFolder: Boolean) {
        if (activeTab.currentPath == AppBrand.HOME_URI) {
            Toast.makeText(this, "Open a folder first.", Toast.LENGTH_SHORT).show(); return
        }
        val input = EditText(this).apply { setText(if (isFolder) "New Folder" else "note.txt"); selectAll() }
        AlertDialog.Builder(this)
            .setTitle(if (isFolder) "New Folder" else "New Text File")
            .setView(input)
            .setPositiveButton("Create") { _, _ ->
                val name = input.text.toString().trim()
                val res = if (isFolder) app.fileOps.createFolder(File(activeTab.currentPath), name)
                else app.fileOps.createTextFile(File(activeTab.currentPath), name)
                Toast.makeText(this, res.summary, Toast.LENGTH_SHORT).show()
                refreshCurrent()
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun promptRename(entry: FileEntry) {
        val input = EditText(this).apply {
            setText(entry.name)
            val dot = if (entry.isDirectory) -1 else entry.name.lastIndexOf('.')
            if (dot > 0) setSelection(0, dot) else selectAll()
        }
        AlertDialog.Builder(this)
            .setTitle("Rename")
            .setView(input)
            .setPositiveButton("Rename") { _, _ ->
                val res = app.fileOps.rename(File(entry.path), input.text.toString().trim())
                if (res.movedPairs.isNotEmpty()) {
                    app.undo.record(UndoRecord(UndoKind.RENAME, "Rename '${entry.name}'", res.movedPairs))
                }
                Toast.makeText(this, res.summary, Toast.LENGTH_SHORT).show()
                clearSelection()
                refreshCurrent()
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun showBatchRenameDialog(items: List<FileEntry>) {
        val layout = LinearLayout(this).apply { orientation = LinearLayout.VERTICAL; setPadding(48, 24, 48, 12) }
        val prefix = EditText(this).apply { hint = "Prefix (optional)" }
        val suffix = EditText(this).apply { hint = "Suffix (optional)" }
        val find = EditText(this).apply { hint = "Find text (optional)" }
        val repl = EditText(this).apply { hint = "Replace with (optional)" }
        val numChk = CheckBox(this).apply { text = "Sequential numbering ({name}_{num})" }
        layout.addView(prefix); layout.addView(suffix); layout.addView(find); layout.addView(repl); layout.addView(numChk)

        AlertDialog.Builder(this)
            .setTitle("Batch Rename (${items.size} items)")
            .setView(layout)
            .setPositiveButton("Preview") { _, _ ->
                val opts = BatchRenameOptions(
                    prefix = prefix.text.toString(),
                    suffix = suffix.text.toString(),
                    findText = find.text.toString(),
                    replaceText = repl.text.toString(),
                    useNumbering = numChk.isChecked
                )
                val preview = app.batchRename.buildPreview(items, opts)
                val hasErr = preview.any { it.hasError }
                val lines = preview.joinToString("\n") {
                    "${it.originalName} → ${it.proposedName}" + if (it.hasError) " [${it.error}]" else ""
                }
                AlertDialog.Builder(this)
                    .setTitle(if (hasErr) "Conflicts Found" else "Confirm Batch Rename")
                    .setMessage(lines)
                    .apply {
                        if (!hasErr) {
                            setPositiveButton("Apply") { _, _ ->
                                val res = app.batchRename.apply(preview)
                                if (res.movedPairs.isNotEmpty()) {
                                    app.undo.record(UndoRecord(UndoKind.BATCH_RENAME, "Batch rename ${res.movedPairs.size} item(s)", res.movedPairs))
                                }
                                Toast.makeText(this@MainActivity, res.summary, Toast.LENGTH_SHORT).show()
                                clearSelection()
                                refreshCurrent()
                            }
                        }
                    }
                    .setNegativeButton("Cancel", null)
                    .show()
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun promptCreateZip(files: List<File>) {
        if (files.isEmpty()) return
        val parent = files.first().parentFile ?: return
        val suggested = if (files.size == 1) "${files.first().nameWithoutExtension}.zip" else "${parent.name}.zip"
        val input = EditText(this).apply { setText(suggested) }
        AlertDialog.Builder(this)
            .setTitle("Create ZIP Archive")
            .setView(input)
            .setPositiveButton("Create") { _, _ ->
                var name = input.text.toString().trim()
                if (!name.lowercase(Locale.ROOT).endsWith(".zip")) name += ".zip"
                val destZip = File(parent, name)
                val cancel = AtomicBoolean(false)
                activeCancelFlag = cancel
                operationBar.visibility = View.VISIBLE
                lifecycleScope.launch(Dispatchers.IO) {
                    val res = app.archives.createZip(files, destZip, cancel) { cur, done, total ->
                        val pct = (done * 100 / total).coerceIn(0, 99)
                        runOnUiThread { operationProgress.progress = pct; operationLabel.text = "Zipping: $cur" }
                    }
                    withContext(Dispatchers.Main) {
                        operationBar.visibility = View.GONE
                        Toast.makeText(this@MainActivity, res.summary, Toast.LENGTH_LONG).show()
                        clearSelection()
                        refreshCurrent()
                    }
                }
            }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun extractZip(zipFile: File) {
        val destDir = File(zipFile.parentFile, zipFile.nameWithoutExtension)
        val cancel = AtomicBoolean(false)
        activeCancelFlag = cancel
        operationBar.visibility = View.VISIBLE
        lifecycleScope.launch(Dispatchers.IO) {
            val res = app.archives.extractZip(zipFile, destDir, cancel, { req ->
                AndroidHelpers.promptConflictSync(this@MainActivity, req)
            }) { cur, done, total ->
                val pct = (done * 100 / total).coerceIn(0, 99)
                runOnUiThread { operationProgress.progress = pct; operationLabel.text = "Extracting: $cur" }
            }
            withContext(Dispatchers.Main) {
                operationBar.visibility = View.GONE
                Toast.makeText(this@MainActivity, res.summary, Toast.LENGTH_LONG).show()
                if (res.errors.isNotEmpty()) {
                    showErrorDialog("Extraction Errors", res.errors.joinToString("\n") { "${it.path}: ${it.message}" })
                }
                refreshCurrent()
            }
        }
    }

    private fun inspectZip(zipFile: File) {
        lifecycleScope.launch(Dispatchers.IO) {
            val summary = runCatching { app.archives.listZipEntries(zipFile) }
            withContext(Dispatchers.Main) {
                summary.onSuccess { list ->
                    val text = list.take(100).joinToString("\n") {
                        "${it.name} (${ByteSizeFormatter.format(it.uncompressedSize)})"
                    } + if (list.size > 100) "\n...and ${list.size - 100} more" else ""
                    AlertDialog.Builder(this@MainActivity)
                        .setTitle("${zipFile.name} (${list.size} entries)")
                        .setMessage(text.ifEmpty { "Empty ZIP archive." })
                        .setPositiveButton("Extract Here") { _, _ -> extractZip(zipFile) }
                        .setNegativeButton("Close", null)
                        .show()
                }.onFailure {
                    Toast.makeText(this@MainActivity, "Invalid or corrupted ZIP: ${it.message}", Toast.LENGTH_LONG).show()
                }
            }
        }
    }

    private fun toggleSearchPanel() {
        if (activeTab.currentPath == AppBrand.HOME_URI) {
            Toast.makeText(this, "Open a folder first to search inside it.", Toast.LENGTH_SHORT).show()
            return
        }
        searchPanel.visibility = if (searchPanel.visibility == View.VISIBLE) View.GONE else View.VISIBLE
        if (searchPanel.visibility == View.VISIBLE) searchInput.requestFocus()
    }

    private fun runSearch() {
        if (activeTab.currentPath == AppBrand.HOME_URI) return
        searchCancelFlag?.set(true)
        val cancel = AtomicBoolean(false)
        searchCancelFlag = cancel
        isSearchActive = true
        searchStatusText.visibility = View.VISIBLE
        searchStatusText.text = "Searching in ${activeTab.title}..."

        val opts = SearchOptions(
            rootPath = activeTab.currentPath,
            query = searchInput.text.toString(),
            extensionFilter = searchExtInput.text.toString(),
            itemFilter = if (chkFilesOnly.isChecked) ItemFilter.FILES_ONLY else ItemFilter.ALL,
            includeHidden = chkSearchHidden.isChecked,
            searchContents = chkSearchContent.isChecked,
            followSymlinks = app.settings.followSymlinks
        )

        val matched = mutableListOf<FileEntry>()
        val snippets = mutableMapOf<String, String>()
        lifecycleScope.launch(Dispatchers.IO) {
            val finalProg = app.search.search(opts, cancel, onMatch = { res ->
                matched.add(res.entry)
                res.matchSnippet?.let { snippets[res.entry.path] = it }
            }) { p ->
                runOnUiThread {
                    searchStatusText.text = "Scanning... ${p.matches} match(es) (${p.scannedItems} items)"
                }
            }
            withContext(Dispatchers.Main) {
                currentItems = matched
                adapter.items = matched
                adapter.snippets = snippets
                adapter.notifyDataSetChanged()
                stateView.visibility = if (matched.isEmpty()) View.VISIBLE else View.GONE
                if (matched.isEmpty()) {
                    stateIcon.setImageResource(R.drawable.ic_search)
                    stateTitle.text = "No matches found"
                    stateMessage.text = "Try a different query or filter."
                }
                itemCountText.text = "${matched.size} matches"
                searchStatusText.text = buildString {
                    append(if (finalProg.cancelled) "Cancelled • " else "Found ")
                    append("${finalProg.matches} match(es) in ${finalProg.scannedItems} items")
                    if (finalProg.skippedDirs > 0) append(" (${finalProg.skippedDirs} skipped)")
                }
            }
        }
    }

    private fun showSortDialog() {
        val cols = arrayOf("Name", "Type", "Size", "Date Modified", "Toggle Asc / Desc")
        AlertDialog.Builder(this)
            .setTitle("Sort by (${app.settings.sortColumn} • ${app.settings.sortOrder})")
            .setItems(cols) { _, which ->
                when (which) {
                    0 -> app.settings.sortColumn = SortColumn.NAME
                    1 -> app.settings.sortColumn = SortColumn.TYPE
                    2 -> app.settings.sortColumn = SortColumn.SIZE
                    3 -> app.settings.sortColumn = SortColumn.DATE
                    4 -> app.settings.sortOrder = if (app.settings.sortOrder == SortOrder.ASC) SortOrder.DESC else SortOrder.ASC
                }
                app.settingsStore.save(app.settings)
                refreshCurrent()
            }.show()
    }

    private fun performUndo() {
        val (ok, msg) = app.undo.undo(app.trash)
        Toast.makeText(this, msg, Toast.LENGTH_SHORT).show()
        if (ok) refreshCurrent()
    }

    private fun pinCurrentFolder() {
        if (activeTab.currentPath == AppBrand.HOME_URI) return
        app.bookmarks.add(activeTab.currentPath)
        rebuildDrawer()
        Toast.makeText(this, "Pinned to bookmarks.", Toast.LENGTH_SHORT).show()
    }

    private fun showBookmarkOptions(b: Bookmark) {
        AlertDialog.Builder(this)
            .setTitle(b.label)
            .setItems(arrayOf("Rename Label", "Remove Bookmark")) { _, which ->
                if (which == 0) {
                    val input = EditText(this).apply { setText(b.label) }
                    AlertDialog.Builder(this)
                        .setTitle("Rename Bookmark")
                        .setView(input)
                        .setPositiveButton("Save") { _, _ -> app.bookmarks.rename(b.id, input.text.toString()); renderHome(); rebuildDrawer() }
                        .setNegativeButton("Cancel", null)
                        .show()
                } else {
                    app.bookmarks.remove(b.id); renderHome(); rebuildDrawer()
                }
            }.show()
    }

    private fun showSelectionOverflow(anchor: View) {
        val pm = PopupMenu(this, anchor)
        pm.menu.add("Select All")
        pm.menu.add("Copy Full Path(s)")
        pm.menu.add("Delete Permanently")
        if (selectedPaths.size == 1) pm.menu.add("Properties")
        pm.menu.add("Cancel Selection")
        pm.setOnMenuItemClickListener {
            when (it.title) {
                "Select All" -> selectAll()
                "Copy Full Path(s)" -> AndroidHelpers.copyText(this, "Paths", selectedPaths.joinToString("\n"))
                "Delete Permanently" -> confirmTrashOrDelete(selectedPaths.map { p -> File(p) }, permanent = true)
                "Properties" -> AndroidHelpers.showProperties(this, app, lifecycleScope, File(selectedPaths.first()))
                "Cancel Selection" -> clearSelection()
            }
            true
        }
        pm.show()
    }

    private fun goUp() {
        if (activeTab.currentPath == AppBrand.HOME_URI) return
        val parent = File(activeTab.currentPath).parentFile
        if (parent != null && parent.exists() && activeTab.currentPath != storageRoot) {
            navigateTo(parent.absolutePath)
        } else {
            navigateTo(AppBrand.HOME_URI)
        }
    }

    private fun promptGoToPath() {
        val input = EditText(this).apply {
            setText(if (activeTab.currentPath == AppBrand.HOME_URI) storageRoot else activeTab.currentPath)
            selectAll()
        }
        AlertDialog.Builder(this)
            .setTitle("Go to Path")
            .setView(input)
            .setPositiveButton("Go") { _, _ -> navigateTo(input.text.toString().trim()) }
            .setNegativeButton("Cancel", null)
            .show()
    }

    private fun openTool(mode: String) {
        val path = if (activeTab.currentPath == AppBrand.HOME_URI) storageRoot else activeTab.currentPath
        toolsLauncher.launch(Intent(this, ToolsActivity::class.java).putExtra("mode", mode).putExtra("path", path))
    }

    private fun showErrorDialog(title: String, details: String) {
        AlertDialog.Builder(this)
            .setTitle(title)
            .setMessage(details)
            .setPositiveButton("Copy Details") { _, _ -> AndroidHelpers.copyText(this, title, details) }
            .setNegativeButton("Close", null)
            .show()
    }
}
