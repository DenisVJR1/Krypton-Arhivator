using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;

namespace KryptonArchiver
{
    class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            try { Console.OutputEncoding = Encoding.UTF8; } catch { }

            if (args.Length > 0)
            {
                if (args[0] == "-p" || args[0] == "--pack") { RunCliPack(args); return; }
                if (args[0] == "-u" || args[0] == "--unpack") { RunCliUnpack(args); return; }
                if (File.Exists(args[0]) && Path.GetExtension(args[0]).ToLower() == ".kpak")
                {
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new KryptonExplorerForm(args[0]));
                    return;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new KryptonExplorerForm(null));
        }

        static void RunCliPack(string[] args)
        {
            if (args.Length < 3) return;
            try { KryptonPack.Pack(args[1], args[2], args.Length >= 4 ? ParseKey(args[3]) : 0xDEADC0DE, Console.WriteLine); }
            catch (Exception ex) { Console.WriteLine("Помилка: " + ex.Message); }
        }

        static void RunCliUnpack(string[] args)
        {
            if (args.Length < 4)
            {
                Console.WriteLine("Для розпакування вкажіть ключ: -u <архів> <папка> <ключ>");
                return;
            }
            try { KryptonPack.Unpack(args[1], args[2], ParseKey(args[3]), Console.WriteLine); }
            catch (Exception ex) { Console.WriteLine("Помилка: " + ex.Message); }
        }

        public static uint ParseKey(string keyText)
        {
            try
            {
                if (keyText.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToUInt32(keyText.Substring(2), 16);
                return Convert.ToUInt32(keyText);
            }
            catch { return 0xDEADC0DE; }
        }
    }

    public class KryptonExplorerForm : Form
    {
        private string _currentRealPath = string.Empty;
        private bool _isViewingArchive = false;
        private string _activeKpakPath = string.Empty;
        private string _currentVirtualPath = string.Empty;
        private List<KryptonFileEntry> _archiveEntries = new List<KryptonFileEntry>();
        private uint _currentArchiveKey = 0xDEADC0DE;

        private Panel _toolbarPanel;
        private Button _btnPack, _btnUnpack, _btnOpenArchive, _btnSystemDrives, _btnUp;
        private Panel _addressPanel;
        private TextBox _txtAddress;
        private Button _btnGoAddress;
        private SplitContainer _mainSplit;
        private TreeView _folderTree;
        private ListView _fileListView;

        private const string ICON_FOLDER = "\uE8B7"; 
        private const string ICON_FILE = "\uE7C3";   
        private const string ICON_KPAK = "\uE7B3";   

        private Font _iconFont;
        private Color _currentFgColor = Color.Black;

        public KryptonExplorerForm(string preloadKpakPath)
        {
            _iconFont = new Font("Segoe Fluent Icons", 12f);
            if (_iconFont.Name != "Segoe Fluent Icons") 
                _iconFont = new Font("Segoe MDL2 Assets", 12f);

            // ПОКРАЩЕННЯ: Завантажуємо іконку для відображення на таскбарі та у вікні
            try
            {
                string iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app_icon.ico");
                if (File.Exists(iconPath))
                {
                    this.Icon = new Icon(iconPath);
                }
            }
            catch { }

            InitializeComponent();
            ResetExplorerLayout();

            if (!string.IsNullOrEmpty(preloadKpakPath) && File.Exists(preloadKpakPath)) OpenKpakArchive(preloadKpakPath);

            SystemEvents.UserPreferenceChanged += (s, e) => ApplyTheme();
        }

        private void InitializeComponent()
        {
            this.Size = new Size(1150, 720);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.Text = "Krypton Archiver Studio Pro";
            this.Font = new Font("Segoe UI", 10f);

            _toolbarPanel = new Panel { Dock = DockStyle.Top, Height = 55 };
            _btnPack = CreateToolbarButton("Pack Folder", PackCurrentSelection);
            _btnUnpack = CreateToolbarButton("Extract All", UnpackSelectionAction);
            _btnOpenArchive = CreateToolbarButton("Open Archive", OpenArchiveDialog);
            _btnSystemDrives = CreateToolbarButton("This PC", (s, e) => ResetExplorerLayout());
            _btnUp = CreateToolbarButton("Go Up", NavigateUp);

            _toolbarPanel.Controls.AddRange(new Control[] { _btnPack, _btnUnpack, _btnOpenArchive, _btnSystemDrives, _btnUp });
            int btnX = 15;
            foreach (Control ctrl in _toolbarPanel.Controls) { ctrl.Location = new Point(btnX, 10); btnX += ctrl.Width + 10; }

            _addressPanel = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(12, 6, 12, 6) };
            _txtAddress = new TextBox { Dock = DockStyle.Fill, Height = 28, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Segoe UI", 10.5f) };
            _txtAddress.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) TriggerAddressNavigate(); };
            _btnGoAddress = new Button { Dock = DockStyle.Right, Width = 80, Text = "Navigate", FlatStyle = FlatStyle.Flat };
            _btnGoAddress.Click += (s, e) => TriggerAddressNavigate();
            _addressPanel.Controls.Add(_txtAddress);
            _addressPanel.Controls.Add(_btnGoAddress);

            _mainSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, SplitterDistance = 260, SplitterWidth = 1 };
            
            _folderTree = new TreeView { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, ItemHeight = 26, HotTracking = true };
            _folderTree.AfterSelect += FolderTree_AfterSelect;
            _folderTree.BeforeExpand += FolderTree_BeforeExpand;
            
            _fileListView = new ListView 
            { 
                Dock = DockStyle.Fill, 
                View = View.Details, 
                FullRowSelect = true, 
                BorderStyle = BorderStyle.None,
                OwnerDraw = true 
            };
            
            _fileListView.DrawColumnHeader += (s, e) => e.DrawDefault = true;
            _fileListView.DrawSubItem += FileListView_DrawSubItem;
            _fileListView.DoubleClick += FileListView_DoubleClick;
            _fileListView.KeyDown += FileListView_KeyDown;
            
            _fileListView.Columns.Add("Name", 380);
            _fileListView.Columns.Add("Size", 110);
            _fileListView.Columns.Add("Type / Date Modified", 200);
            _fileListView.Columns.Add("SHA-256 Checksum", 220);

            _mainSplit.Panel1.Controls.Add(_folderTree);
            _mainSplit.Panel2.Controls.Add(_fileListView);

            this.Controls.Add(_mainSplit);
            this.Controls.Add(_addressPanel);
            this.Controls.Add(_toolbarPanel);
        }

        private Button CreateToolbarButton(string text, EventHandler clickEvent)
        {
            Button btn = new Button { Width = 110, Height = 35, Text = text, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI Semibold", 9.5f) };
            btn.FlatAppearance.BorderSize = 0;
            btn.Click += clickEvent;
            return btn;
        }

        private void FileListView_DrawSubItem(object sender, DrawListViewSubItemEventArgs e)
        {
            bool isSelected = e.Item.Selected;
            Color textBrushColor = _currentFgColor;

            if (isSelected)
            {
                e.Graphics.FillRectangle(IsWindowsDarkMode() ? Brushes.DimGray : Brushes.LightBlue, e.Bounds);
            }
            else
            {
                using (Brush bg = new SolidBrush(_fileListView.BackColor)) e.Graphics.FillRectangle(bg, e.Bounds);
            }

            if (e.ColumnIndex == 0)
            {
                string type = e.Item.ImageKey;
                string iconGlyph = ICON_FILE;
                Color iconColor = _currentFgColor;

                if (type == "folder") { iconGlyph = ICON_FOLDER; iconColor = Color.FromArgb(0, 120, 215); }
                else if (type == "kpak") { iconGlyph = ICON_KPAK; iconColor = Color.FromArgb(138, 43, 226); }

                using (Brush ib = new SolidBrush(iconColor))
                {
                    e.Graphics.DrawString(iconGlyph, _iconFont, ib, e.Bounds.X + 4, e.Bounds.Y + 4);
                }

                using (Brush tb = new SolidBrush(textBrushColor))
                {
                    e.Graphics.DrawString(e.SubItem.Text, _fileListView.Font, tb, e.Bounds.X + 28, e.Bounds.Y + 4);
                }
            }
            else
            {
                using (Brush tb = new SolidBrush(textBrushColor))
                {
                    e.Graphics.DrawString(e.SubItem.Text, _fileListView.Font, tb, e.Bounds.X + 6, e.Bounds.Y + 4);
                }
            }
        }

        private void ApplyTheme()
        {
            bool isDark = IsWindowsDarkMode();

            Color bg = isDark ? Color.FromArgb(24, 24, 24) : Color.FromArgb(255, 255, 255);
            _currentFgColor = isDark ? Color.FromArgb(242, 242, 242) : Color.FromArgb(30, 30, 30);
            Color panelBg = isDark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243);
            Color itemHover = isDark ? Color.FromArgb(45, 45, 45) : Color.FromArgb(230, 230, 230);
            Color border = isDark ? Color.FromArgb(50, 50, 50) : Color.FromArgb(220, 220, 220);

            this.BackColor = bg;
            this.ForeColor = _currentFgColor;

            _toolbarPanel.BackColor = panelBg;
            _addressPanel.BackColor = bg;
            _mainSplit.BackColor = border;

            _txtAddress.BackColor = panelBg;
            _txtAddress.ForeColor = _currentFgColor;
            _txtAddress.BorderStyle = BorderStyle.FixedSingle;

            _folderTree.BackColor = bg;
            _folderTree.ForeColor = _currentFgColor;

            _fileListView.BackColor = bg;
            _fileListView.ForeColor = _currentFgColor;

            _btnGoAddress.BackColor = panelBg;
            _btnGoAddress.ForeColor = _currentFgColor;
            _btnGoAddress.FlatAppearance.BorderColor = border;

            foreach (Button btn in _toolbarPanel.Controls)
            {
                btn.BackColor = isDark ? Color.FromArgb(42, 42, 42) : Color.FromArgb(255, 255, 255);
                btn.ForeColor = _currentFgColor;
                btn.FlatAppearance.MouseOverBackColor = itemHover;
            }
            
            _fileListView.Invalidate(); 
        }

        private bool IsWindowsDarkMode()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    return (int)key.GetValue("AppsUseLightTheme", 1) == 0;
                }
            }
            catch { return false; }
        }

        private void ResetExplorerLayout()
        {
            _isViewingArchive = false;
            _activeKpakPath = string.Empty;
            _currentVirtualPath = string.Empty;
            _currentArchiveKey = 0xDEADC0DE;
            _archiveEntries.Clear();

            _folderTree.Nodes.Clear();
            try
            {
                foreach (string drive in Directory.GetLogicalDrives())
                {
                    TreeNode driveNode = new TreeNode(drive) { Tag = "DISK:" + drive };
                    driveNode.Nodes.Add(new TreeNode("Loading..."));
                    _folderTree.Nodes.Add(driveNode);
                }
            }
            catch { }

            string[] systemDrives = Directory.GetLogicalDrives();
            if (systemDrives.Length > 0) NavigateToRealPath(systemDrives[0]);
            ApplyTheme();
        }

        private void FolderTree_AfterSelect(object sender, TreeViewEventArgs e)
        {
            string tagText = e.Node.Tag as string;
            if (string.IsNullOrEmpty(tagText)) return;

            if (tagText.StartsWith("DISK:"))
            {
                NavigateToRealPath(tagText.Substring("DISK:".Length));
            }
            else if (tagText.StartsWith("ARCHIVE_ROOT:"))
            {
                _isViewingArchive = true;
                _currentVirtualPath = string.Empty;
                _txtAddress.Text = _activeKpakPath = tagText.Substring("ARCHIVE_ROOT:".Length);
                PopulateFileListView();
            }
            else if (tagText.StartsWith("ARCHIVE_DIR:"))
            {
                _isViewingArchive = true;
                _currentVirtualPath = tagText.Substring("ARCHIVE_DIR:".Length);
                _txtAddress.Text = _activeKpakPath + "\\" + _currentVirtualPath.Replace('/', '\\');
                PopulateFileListView();
            }
        }

        private void FolderTree_BeforeExpand(object sender, TreeViewCancelEventArgs e)
        {
            TreeNode node = e.Node;
            string tagText = node.Tag as string;
            if (string.IsNullOrEmpty(tagText)) return;

            if (node.Nodes.Count == 1 && node.Nodes[0].Text == "Loading...")
            {
                node.Nodes.Clear();
                if (tagText.StartsWith("DISK:"))
                {
                    try
                    {
                        string realPath = tagText.Substring("DISK:".Length);
                        foreach (string subDir in Directory.GetDirectories(realPath))
                        {
                            DirectoryInfo di = new DirectoryInfo(subDir);
                            TreeNode subNode = new TreeNode(di.Name) { Tag = "DISK:" + di.FullName };
                            subNode.Nodes.Add(new TreeNode("Loading..."));
                            node.Nodes.Add(subNode);
                        }
                    }
                    catch { }
                }
            }
        }

        private void NavigateToRealPath(string path)
        {
            _isViewingArchive = false;
            _activeKpakPath = string.Empty;
            _currentVirtualPath = string.Empty;
            _currentRealPath = Path.GetFullPath(path);
            _txtAddress.Text = _currentRealPath;
            PopulateFileListView();
        }

        private void OpenKpakArchive(string kpakPath)
        {
            using (var keyDlg = new KeyInputDialogForm())
            {
                if (keyDlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        uint decryptionKey = keyDlg.SelectedKey;
                        
                        List<KryptonFileEntry> tempEntries = KryptonPack.ReadArchiveMetadata(kpakPath, decryptionKey); 

                        _archiveEntries = tempEntries;
                        _currentArchiveKey = decryptionKey;
                        _isViewingArchive = true;
                        _activeKpakPath = Path.GetFullPath(kpakPath);
                        _currentVirtualPath = string.Empty;
                        _txtAddress.Text = _activeKpakPath;

                        TreeNode archiveNode = new TreeNode(Path.GetFileName(kpakPath)) { Tag = "ARCHIVE_ROOT:" + _activeKpakPath };
                        
                        HashSet<string> addedDirs = new HashSet<string>();
                        foreach (var entry in _archiveEntries)
                        {
                            string rel = entry.RelativePath.Replace('\\', '/');
                            int idx = rel.LastIndexOf('/');
                            if (idx != -1)
                            {
                                string dirPath = rel.Substring(0, idx);
                                if (addedDirs.Add(dirPath))
                                {
                                    TreeNode vDirNode = new TreeNode(dirPath) { Tag = "ARCHIVE_DIR:" + dirPath };
                                    archiveNode.Nodes.Add(vDirNode);
                                }
                            }
                        }

                        _folderTree.Nodes.Add(archiveNode);
                        _folderTree.SelectedNode = archiveNode;
                        archiveNode.Expand();

                        PopulateFileListView();
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Помилка дешифрування! Неправильний ключ дешифрування або пошкоджена файлова таблиця.\n\nДеталі: " + ex.Message, 
                            "Krypton Security Access Denied", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        
                        // ПОКРАЩЕНО: Повертаємо на безпечне системне дерево, а не відкриваємо багнутий порожній архів
                        ResetExplorerLayout();
                    }
                }
                else
                {
                    // ПОКРАЩЕНО: Безболісне скасування операції
                    if (!_isViewingArchive) PopulateFileListView();
                }
            }
        }

        private void PopulateFileListView()
        {
            _fileListView.Items.Clear();

            if (!_isViewingArchive)
            {
                try
                {
                    DirectoryInfo parent = Directory.GetParent(_currentRealPath);
                    if (parent != null) 
                    {
                        ListViewItem itemUp = new ListViewItem("..") { Tag = "DISK_UP:" + parent.FullName, ImageKey = "folder" };
                        itemUp.SubItems.Add("");
                        itemUp.SubItems.Add("Up Directory");
                        _fileListView.Items.Add(itemUp);
                    }

                    foreach (string dir in Directory.GetDirectories(_currentRealPath))
                    {
                        DirectoryInfo di = new DirectoryInfo(dir);
                        ListViewItem item = new ListViewItem(di.Name) { Tag = "DISK_DIR:" + di.FullName, ImageKey = "folder" };
                        item.SubItems.Add("<DIR>");
                        item.SubItems.Add(di.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                        _fileListView.Items.Add(item);
                    }

                    foreach (string file in Directory.GetFiles(_currentRealPath))
                    {
                        FileInfo fi = new FileInfo(file);
                        string key = fi.Extension.ToLower() == ".kpak" ? "kpak" : "file";
                        ListViewItem item = new ListViewItem(fi.Name) { Tag = "DISK_FILE:" + fi.FullName, ImageKey = key };
                        item.SubItems.Add(FormatSize(fi.Length));
                        item.SubItems.Add(fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm"));
                        _fileListView.Items.Add(item);
                    }
                }
                catch { }
            }
            else
            {
                try
                {
                    _fileListView.Items.Add(new ListViewItem("..") { Tag = "VIRTUAL_UP", ImageKey = "folder" });
                    HashSet<string> virtualDirs = new HashSet<string>();
                    List<KryptonFileEntry> virtualFiles = new List<KryptonFileEntry>();

                    foreach (var entry in _archiveEntries)
                    {
                        string rel = entry.RelativePath.Replace('\\', '/');
                        if (string.IsNullOrEmpty(_currentVirtualPath))
                        {
                            int idx = rel.IndexOf('/');
                            if (idx == -1) virtualFiles.Add(entry); else virtualDirs.Add(rel.Substring(0, idx));
                        }
                        else
                        {
                            string vPrefix = _currentVirtualPath.Replace('\\', '/') + "/";
                            if (rel.StartsWith(vPrefix, StringComparison.OrdinalIgnoreCase))
                            {
                                string remaining = rel.Substring(vPrefix.Length);
                                int idx = remaining.IndexOf('/');
                                if (idx == -1) virtualFiles.Add(entry); else virtualDirs.Add(remaining.Substring(0, idx));
                            }
                        }
                    }

                    foreach (string vd in virtualDirs)
                    {
                        ListViewItem item = new ListViewItem(vd) { Tag = "VIRTUAL_DIR:" + vd, ImageKey = "folder" };
                        item.SubItems.Add("<DIR>");
                        item.SubItems.Add("Virtual Folder");
                        _fileListView.Items.Add(item);
                    }

                    foreach (var vf in virtualFiles)
                    {
                        ListViewItem item = new ListViewItem(Path.GetFileName(vf.RelativePath)) { Tag = "VIRTUAL_FILE:" + vf.RelativePath, ImageKey = "file" };
                        item.SubItems.Add(FormatSize(vf.OriginalSize));
                        item.SubItems.Add(FormatSize(vf.CompressedSize));
                        item.SubItems.Add(GetHashString(vf.Sha256Hash));
                        _fileListView.Items.Add(item);
                    }
                }
                catch { }
            }
        }

        private void FileListView_DoubleClick(object sender, EventArgs e)
        {
            if (_fileListView.SelectedItems.Count == 0) return;
            string tagText = _fileListView.SelectedItems[0].Tag as string;

            if (!_isViewingArchive)
            {
                if (tagText.StartsWith("DISK_UP:") || tagText.StartsWith("DISK_DIR:"))
                {
                    string targetPath = tagText.Substring(tagText.IndexOf(':') + 1);
                    NavigateToRealPath(targetPath);
                }
                else if (tagText.StartsWith("DISK_FILE:"))
                {
                    string filePath = tagText.Substring("DISK_FILE:".Length);
                    if (Path.GetExtension(filePath).ToLower() == ".kpak") OpenKpakArchive(filePath);
                    else { try { Process.Start(filePath); } catch { } }
                }
            }
            else
            {
                if (tagText == "VIRTUAL_UP") NavigateUp(null, null);
                else if (tagText.StartsWith("VIRTUAL_DIR:"))
                {
                    string subName = tagText.Substring("VIRTUAL_DIR:".Length);
                    _currentVirtualPath = string.IsNullOrEmpty(_currentVirtualPath) ? subName : _currentVirtualPath + "/" + subName;
                    _txtAddress.Text = _activeKpakPath + "\\" + _currentVirtualPath.Replace('/', '\\');
                    PopulateFileListView();
                }
                else if (tagText.StartsWith("VIRTUAL_FILE:"))
                {
                    string virtualFilePath = tagText.Substring("VIRTUAL_FILE:".Length);
                    string tempDir = Path.Combine(Path.GetTempPath(), "KryptonStudioTemp_" + Path.GetRandomFileName());
                    
                    try
                    {
                        Directory.CreateDirectory(tempDir);
                        
                        KryptonPack.UnpackSelected(_activeKpakPath, tempDir, new List<string> { virtualFilePath }, _currentArchiveKey);
                        
                        string extractedFile = Path.Combine(tempDir, virtualFilePath);
                        if (!File.Exists(extractedFile)) throw new Exception("Помилка обробки дешифрування файлу.");

                        Process.Start(extractedFile);
                    }
                    catch (Exception ex)
                    {
                        if (Directory.Exists(tempDir)) try { Directory.Delete(tempDir, true); } catch { }
                        MessageBox.Show("Не вдалося розшифрувати файл!\nКод XOR " + string.Format("0x{0:X}", _currentArchiveKey) + " вказано невірно.\n\nПомилка: " + ex.Message, 
                            "Помилка Ключа Дешифрування", MessageBoxButtons.OK, MessageBoxIcon.Stop);
                    }
                }
            }
        }

        private void NavigateUp(object sender, EventArgs e)
        {
            if (!_isViewingArchive)
            {
                DirectoryInfo parent = Directory.GetParent(_currentRealPath);
                if (parent != null) NavigateToRealPath(parent.FullName);
            }
            else
            {
                if (string.IsNullOrEmpty(_currentVirtualPath)) ResetExplorerLayout();
                else
                {
                    int idx = _currentVirtualPath.Replace('\\', '/').LastIndexOf('/');
                    _currentVirtualPath = idx == -1 ? string.Empty : _currentVirtualPath.Substring(0, idx);
                    _txtAddress.Text = _activeKpakPath + (string.IsNullOrEmpty(_currentVirtualPath) ? "" : "\\" + _currentVirtualPath.Replace('/', '\\'));
                    PopulateFileListView();
                }
            }
        }

        private void TriggerAddressNavigate()
        {
            string target = _txtAddress.Text.Trim();
            if (string.IsNullOrEmpty(target)) return;

            if (Directory.Exists(target)) NavigateToRealPath(target);
            else if (File.Exists(target))
            {
                if (Path.GetExtension(target).ToLower() == ".kpak") OpenKpakArchive(target);
                else { try { Process.Start(target); } catch { } }
            }
        }

        private void PackCurrentSelection(object sender, EventArgs e)
        {
            if (_isViewingArchive) return;
            using (var pDlg = new PackDialogForm(_currentRealPath))
            {
                if (pDlg.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        KryptonPack.Pack(pDlg.SourceFolder, pDlg.TargetArchive, pDlg.ObfuscationKey, null);
                        
                        // ПОКРАЩЕНО: Оновлюємо список файлів, щоб одразу побачити згенерований архів
                        PopulateFileListView();
                        MessageBox.Show("Archived successfully!", "Krypton", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
                }
            }
        }

        private void UnpackSelectionAction(object sender, EventArgs e)
        {
            if (!_isViewingArchive) return;
            FolderBrowserDialog dlg = new FolderBrowserDialog();
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                try
                {
                    KryptonPack.Unpack(_activeKpakPath, dlg.SelectedPath, _currentArchiveKey, null);
                    MessageBox.Show("Extracted successfully!", "Krypton", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error); }
            }
        }

        private void OpenArchiveDialog(object sender, EventArgs e)
        {
            OpenFileDialog dlg = new OpenFileDialog { Filter = "Krypton Archive (*.kpak)|*.kpak" };
            if (dlg.ShowDialog() == DialogResult.OK) OpenKpakArchive(dlg.FileName);
        }

        private void FileListView_KeyDown(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Back) { NavigateUp(null, null); e.Handled = true; } }

        private string FormatSize(long bytes)
        {
            string[] Suffix = { "B", "KB", "MB", "GB" }; int i = 0; double dblS = bytes;
            while (dblS >= 1024 && i < Suffix.Length - 1) { i++; dblS /= 1024; }
            return string.Format("{0:0.##} {1}", dblS, Suffix[i]);
        }

        private string GetHashString(byte[] hash)
        {
            if (hash == null) return string.Empty;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Math.Min(hash.Length, 6); i++) sb.Append(hash[i].ToString("X2"));
            return sb.ToString() + "...";
        }
    }

    public class KeyInputDialogForm : Form
    {
        public uint SelectedKey { get { return Program.ParseKey(_txtKey.Text); } }
        private TextBox _txtKey;

        public KeyInputDialogForm()
        {
            this.Size = new Size(400, 160);
            this.StartPosition = FormStartPosition.CenterParent;
            this.Text = "Введіть ключ дешифрування";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;

            Label lblInfo = new Label { Location = new Point(20, 20), Width = 350, Text = "Архів захищено. Введіть XOR-ключ (наприклад, 0xDEADC0DE):" };
            _txtKey = new TextBox { Location = new Point(20, 50), Width = 340, Text = "0xDEADC0DE", BorderStyle = BorderStyle.FixedSingle };

            Button btnOk = new Button { Location = new Point(140, 85), Width = 100, Height = 28, Text = "OK", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat };
            Button btnCancel = new Button { Location = new Point(250, 85), Width = 110, Height = 28, Text = "Скасувати", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat };

            this.Controls.AddRange(new Control[] { lblInfo, _txtKey, btnOk, btnCancel });

            bool isDark = false;
            try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) isDark = (int)key.GetValue("AppsUseLightTheme", 1) == 0; } catch { }
            
            Color bg = isDark ? Color.FromArgb(32, 32, 32) : Color.White;
            Color fg = isDark ? Color.White : Color.Black;
            Color inputBg = isDark ? Color.FromArgb(45, 45, 45) : Color.FromArgb(245, 245, 245);

            this.BackColor = bg; this.ForeColor = fg;
            _txtKey.BackColor = inputBg; _txtKey.ForeColor = fg;
            btnOk.BackColor = inputBg; btnOk.ForeColor = fg;
            btnCancel.BackColor = inputBg; btnCancel.ForeColor = fg;
        }
    }

    public class PackDialogForm : Form
    {
        public string SourceFolder { get { return _txtSrc.Text; } }
        public string TargetArchive { get { return _txtDest.Text; } }
        public uint ObfuscationKey { get { return Program.ParseKey(_txtKey.Text); } }

        private TextBox _txtSrc, _txtDest, _txtKey;

        public PackDialogForm(string defaultSrc)
        {
            this.Size = new Size(550, 230);
            this.StartPosition = FormStartPosition.CenterParent;
            this.Text = "Archive Options";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;

            Label lblSrc = new Label { Location = new Point(20, 25), Width = 120, Text = "Source Folder:" };
            _txtSrc = new TextBox { Location = new Point(150, 22), Width = 260, Text = defaultSrc, BorderStyle = BorderStyle.FixedSingle };
            
            Label lblDest = new Label { Location = new Point(20, 65), Width = 120, Text = "Output .kpak:" };
            _txtDest = new TextBox { Location = new Point(150, 62), Width = 260, BorderStyle = BorderStyle.FixedSingle };
            try { _txtDest.Text = Path.Combine(Path.GetDirectoryName(defaultSrc) ?? defaultSrc, Path.GetFileName(defaultSrc) + ".kpak"); } catch { }

            Label lblKey = new Label { Location = new Point(20, 105), Width = 120, Text = "XOR Key (Hex):" };
            _txtKey = new TextBox { Location = new Point(150, 102), Width = 120, Text = "0xDEADC0DE", BorderStyle = BorderStyle.FixedSingle };

            Button btnOk = new Button { Location = new Point(150, 145), Width = 120, Height = 30, Text = "Create", DialogResult = DialogResult.OK, FlatStyle = FlatStyle.Flat };
            Button btnCancel = new Button { Location = new Point(280, 145), Width = 100, Height = 30, Text = "Cancel", DialogResult = DialogResult.Cancel, FlatStyle = FlatStyle.Flat };

            this.Controls.AddRange(new Control[] { lblSrc, _txtSrc, lblDest, _txtDest, lblKey, _txtKey, btnOk, btnCancel });
            
            bool isDark = IsWindowsDarkMode();
            Color bg = isDark ? Color.FromArgb(32, 32, 32) : Color.White;
            Color fg = isDark ? Color.White : Color.Black;
            Color inputBg = isDark ? Color.FromArgb(45, 45, 45) : Color.FromArgb(245, 245, 245);

            this.BackColor = bg;
            this.ForeColor = fg;
            _txtSrc.BackColor = inputBg; _txtSrc.ForeColor = fg;
            _txtDest.BackColor = inputBg; _txtDest.ForeColor = fg;
            _txtKey.BackColor = inputBg; _txtKey.ForeColor = fg;
            btnOk.BackColor = inputBg; btnOk.ForeColor = fg;
            btnCancel.BackColor = inputBg; btnCancel.ForeColor = fg;
        }

        private bool IsWindowsDarkMode()
        {
            try { using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize")) return (int)key.GetValue("AppsUseLightTheme", 1) == 0; }
            catch { return false; }
        }
    }
}