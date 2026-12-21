using System.Diagnostics;
using System.Runtime.InteropServices;
using CodeSnap.Core;

namespace CodeSnap;

internal sealed class MainForm : Form
{
    private const int WM_HOTKEY = 0x0312;
    private const int HotkeyId = 0x5153; // "QS"
    private const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private readonly PreviewBox _preview = new();
    private readonly ListView _list = new();
    private readonly TextBox _content = new();
    private readonly Button _copyButton = new();
    private readonly Button _openButton = new();
    private readonly ToolStripButton _autoCopy = new();
    private readonly ToolStripStatusLabel _status = new();
    private readonly string? _startupFile;

    private Bitmap? _image;
    private List<DecodedCode> _codes = new();
    private List<int> _pageOf = new();
    private int _decodeVersion;
    private bool _capturing;
    private bool _hotkeyRegistered;

    public MainForm(string? startupFile)
    {
        _startupFile = startupFile;
        Text = "CodeSnap — QR, Barcode & PDF417 Reader";
        Font = new Font("Segoe UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(1040, 640);
        MinimumSize = new Size(720, 440);
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;
        AllowDrop = true;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { /* default icon */ }

        BuildUi();
        ShowCodes();
    }

    // ---------------------------------------------------------------- layout

    private void BuildUi()
    {
        var tools = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(6, 4, 6, 4),
            ImageScalingSize = new Size(20, 20),
            RenderMode = ToolStripRenderMode.System,
        };
        tools.Items.Add(Tool("📂  Open file…", "Open an image file (Ctrl+O)", async () => await OpenFileAsync()));
        tools.Items.Add(Tool("📋  Paste", "Decode the image on the clipboard (Ctrl+V)", async () => await PasteAsync()));
        tools.Items.Add(Tool("✂  Capture region", "Drag a rectangle anywhere on screen (Ctrl+Alt+Q, works from any app)",
            async () => await CaptureRegionAsync()));
        tools.Items.Add(new ToolStripSeparator());
        tools.Items.Add(Tool("Copy all", "Copy every decoded text, one per line", CopyAll));
        tools.Items.Add(Tool("Clear", "Clear the image and results", Clear));
        tools.Items.Add(new ToolStripSeparator());
        _autoCopy.Text = "Auto-copy result";
        _autoCopy.CheckOnClick = true;
        _autoCopy.ToolTipText = "Copy the decoded text to the clipboard as soon as a code is found";
        _autoCopy.DisplayStyle = ToolStripItemDisplayStyle.Text;
        tools.Items.Add(_autoCopy);

        _preview.Dock = DockStyle.Fill;
        _preview.Placeholder =
            "Open an image file, paste an image (Ctrl+V), drop a file here,\n" +
            "or capture a screen region (Ctrl+Alt+Q).\n\n" +
            "Reads QR codes, PDF417, Data Matrix, Aztec and barcodes\n" +
            "(Code 128, Code 39, Code 93, EAN, UPC, ITF, Codabar, GS1 DataBar).";
        _preview.CodeClicked += (_, i) => SelectCode(i);

        _list.Dock = DockStyle.Fill;
        _list.View = View.Details;
        _list.FullRowSelect = true;
        _list.HideSelection = false;
        _list.MultiSelect = false;
        _list.HeaderStyle = ColumnHeaderStyle.Nonclickable;
        _list.Columns.Add("#", 36);
        _list.Columns.Add("Type", 100);
        _list.Columns.Add("Content", 260);
        _list.SelectedIndexChanged += (_, _) => OnSelectionChanged();
        _list.DoubleClick += (_, _) => CopySelected();
        _list.Resize += (_, _) => _list.Columns[2].Width = Math.Max(120, _list.ClientSize.Width - 36 - 100 - 4);
        var menu = new ContextMenuStrip();
        menu.Items.Add("Copy", null, (_, _) => CopySelected());
        menu.Items.Add("Copy all", null, (_, _) => CopyAll());
        _list.ContextMenuStrip = menu;

        _content.Dock = DockStyle.Fill;
        _content.Multiline = true;
        _content.ReadOnly = true;
        _content.BackColor = SystemColors.Window;
        _content.ScrollBars = ScrollBars.Vertical;
        _content.Font = new Font("Consolas", 10f);

        _copyButton.Text = "Copy";
        _copyButton.AutoSize = true;
        _copyButton.Click += (_, _) => CopySelected();
        _openButton.Text = "Open link";
        _openButton.AutoSize = true;
        _openButton.Click += (_, _) => OpenSelectedLink();

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false };
        buttons.Controls.Add(_copyButton);
        buttons.Controls.Add(_openButton);

        var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(4, 8, 8, 8) };
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        right.Controls.Add(Caption("Codes found"), 0, 0);
        right.Controls.Add(_list, 0, 1);
        right.Controls.Add(Caption("Content"), 0, 2);
        right.Controls.Add(_content, 0, 3);
        right.Controls.Add(buttons, 0, 4);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Vertical, FixedPanel = FixedPanel.Panel2 };
        split.Panel1.Controls.Add(_preview);
        split.Panel1.Padding = new Padding(8, 8, 4, 8);
        split.Panel2.Controls.Add(right);

        var statusStrip = new StatusStrip { SizingGrip = true };
        _status.Spring = true;
        _status.TextAlign = ContentAlignment.MiddleLeft;
        statusStrip.Items.Add(_status);

        Controls.Add(split);
        Controls.Add(tools);
        Controls.Add(statusStrip);

        Load += (_, _) =>
        {
            split.SplitterDistance = Math.Max(200, split.Width - LogicalToDeviceUnits(420));
            SetStatus(_hotkeyRegistered
                ? "Ready. Press Ctrl+Alt+Q anywhere to capture a screen region."
                : "Ready. (Ctrl+Alt+Q is used by another app, so use the Capture region button.)");
        };
        Shown += async (_, _) =>
        {
            if (_startupFile != null) await LoadFileAsync(_startupFile);
        };
    }

    private static ToolStripButton Tool(string text, string tip, Action onClick)
    {
        var b = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(4, 2, 4, 2) };
        b.Click += (_, _) => onClick();
        return b;
    }

    private static Label Caption(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Font = new Font("Segoe UI Semibold", 9f),
        Margin = new Padding(3, 4, 3, 2),
    };

    // ---------------------------------------------------------------- inputs

    private async Task OpenFileAsync()
    {
        using var dlg = new OpenFileDialog { Title = "Open an image with a code", Filter = ImageInput.OpenFilter };
        if (dlg.ShowDialog(this) == DialogResult.OK) await LoadFileAsync(dlg.FileName);
    }

    private async Task LoadFileAsync(string path)
    {
        List<Bitmap> pages;
        try
        {
            pages = ImageInput.LoadPages(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OutOfMemoryException)
        {
            SetStatus($"Could not open {Path.GetFileName(path)}: not a readable image.");
            MessageBox.Show(this, $"\"{Path.GetFileName(path)}\" could not be opened as an image.\n\n{ex.Message}",
                "CodeSnap", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        await ShowAndDecodeAsync(pages, Path.GetFileName(path));
    }

    private async Task PasteAsync()
    {
        var bmp = ImageInput.FromClipboard(out var file, out var problem);
        if (bmp == null)
        {
            SetStatus(problem ?? "The clipboard has no image.");
            return;
        }
        await ShowAndDecodeAsync([bmp], file != null ? Path.GetFileName(file) : "Clipboard image");
    }

    private async Task CaptureRegionAsync()
    {
        if (_capturing) return;
        _capturing = true;
        Bitmap? region = null;
        bool wasVisible = Visible;
        try
        {
            if (wasVisible)
            {
                Hide();
                await Task.Delay(250); // let the window fade out before the screen is frozen
            }
            region = RegionCaptureForm.SelectRegion();
        }
        catch (Exception ex)
        {
            SetStatus("Screen capture failed: " + ex.Message);
        }
        finally
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            _capturing = false;
        }

        if (region != null) await ShowAndDecodeAsync([region], "Screen region");
        else SetStatus("Capture cancelled.");
    }

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        var data = e.Data;
        bool ok = data != null &&
                  ((data.GetData(DataFormats.FileDrop) is string[] files && files.Any(ImageInput.IsImageFile)) ||
                   data.GetDataPresent(DataFormats.Bitmap));
        e.Effect = ok ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override async void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] files && files.FirstOrDefault(ImageInput.IsImageFile) is { } file)
            await LoadFileAsync(file);
        else if (e.Data?.GetData(DataFormats.Bitmap) is Image img)
            await ShowAndDecodeAsync([ImageInput.ToArgb(img)], "Dropped image");
    }

    protected override async void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        // Leave Ctrl+V/C to the text box when it has focus and text is selected.
        if (e.Control && !e.Alt && e.KeyCode == Keys.V)
        {
            e.SuppressKeyPress = true;
            await PasteAsync();
        }
        else if (e.Control && !e.Alt && e.KeyCode == Keys.O)
        {
            e.SuppressKeyPress = true;
            await OpenFileAsync();
        }
        else if (e.Control && !e.Alt && e.KeyCode == Keys.C && !(_content.Focused && _content.SelectionLength > 0))
        {
            e.SuppressKeyPress = true;
            CopySelected();
        }
    }

    // ---------------------------------------------------------------- global hotkey

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        _hotkeyRegistered = RegisterHotKey(Handle, HotkeyId, MOD_CONTROL | MOD_ALT | MOD_NOREPEAT, (uint)Keys.Q);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_hotkeyRegistered) UnregisterHotKey(Handle, HotkeyId);
        _hotkeyRegistered = false;
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId)
            BeginInvoke(async () => await CaptureRegionAsync());
    }

    // ---------------------------------------------------------------- decoding

    private async Task ShowAndDecodeAsync(List<Bitmap> pages, string source)
    {
        int version = ++_decodeVersion;
        var old = _image;
        _image = pages[0];
        _preview.Image = _image;
        old?.Dispose();
        _codes = new();
        _pageOf = new();
        ShowCodes();
        SetStatus($"Decoding {source}…");
        UseWaitCursor = true;

        var codes = new List<DecodedCode>();
        var pageOf = new List<int>();
        try
        {
            for (int i = 0; i < pages.Count; i++)
            {
                var found = await ImageInput.DecodeAsync(pages[i]);
                codes.AddRange(found);
                pageOf.AddRange(found.Select(_ => i + 1));
            }
        }
        catch (Exception ex)
        {
            if (version == _decodeVersion) SetStatus("Decoding failed: " + ex.Message);
            return;
        }
        finally
        {
            for (int i = 1; i < pages.Count; i++) pages[i].Dispose();
            if (version == _decodeVersion) UseWaitCursor = false;
        }
        if (version != _decodeVersion) return; // a newer image replaced this one

        _codes = codes;
        _pageOf = pageOf;
        _preview.SetCodes(codes.Where((_, i) => pageOf[i] == 1).ToList());
        ShowCodes();

        string size = $"{_image.Width} × {_image.Height}";
        string pagesNote = pages.Count > 1 ? $", {pages.Count} pages" : "";
        if (codes.Count == 0)
        {
            SetStatus($"{source} ({size}{pagesNote}): no code found. Try a sharper image or select just the code.");
            return;
        }
        SetStatus($"{source} ({size}{pagesNote}): found {codes.Count} code{(codes.Count == 1 ? "" : "s")}.");
        if (_autoCopy.Checked)
        {
            CopyText(string.Join(Environment.NewLine, codes.Select(c => c.Text)), quiet: true);
            SetStatus(_status.Text + " Copied to clipboard.");
        }
    }

    private void ShowCodes()
    {
        bool multiPage = _pageOf.Count > 0 && _pageOf.Max() > 1;
        _list.BeginUpdate();
        _list.Items.Clear();
        for (int i = 0; i < _codes.Count; i++)
        {
            var c = _codes[i];
            var num = multiPage ? $"{i + 1} (p{_pageOf[i]})" : (i + 1).ToString();
            var oneLine = c.Text.Replace("\r", " ").Replace("\n", " ");
            _list.Items.Add(new ListViewItem([num, c.Format, oneLine]));
        }
        _list.EndUpdate();
        if (_codes.Count > 0) SelectCode(0);
        else OnSelectionChanged();
    }

    private void SelectCode(int index)
    {
        if (index < 0 || index >= _list.Items.Count) return;
        _list.Items[index].Selected = true;
        _list.Items[index].Focused = true;
        _list.EnsureVisible(index);
    }

    private DecodedCode? SelectedCode =>
        _list.SelectedIndices.Count > 0 && _list.SelectedIndices[0] < _codes.Count ? _codes[_list.SelectedIndices[0]] : null;

    private void OnSelectionChanged()
    {
        var code = SelectedCode;
        int index = code == null ? -1 : _list.SelectedIndices[0];
        // The preview only shows page 1, so only its codes can be highlighted.
        _preview.Selected = index >= 0 && _pageOf[index] == 1 ? index : -1;
        _content.Text = code == null ? "" : code.Text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        _copyButton.Enabled = code != null;
        _openButton.Enabled = code?.IsLink == true;
    }

    // ---------------------------------------------------------------- actions

    private void CopySelected()
    {
        if (SelectedCode is { } c) CopyText(c.Text);
    }

    private void CopyAll()
    {
        if (_codes.Count == 0) { SetStatus("Nothing to copy yet."); return; }
        CopyText(string.Join(Environment.NewLine, _codes.Select(c => c.Text)));
    }

    private void CopyText(string text, bool quiet = false)
    {
        if (string.IsNullOrEmpty(text)) return;
        try
        {
            Clipboard.SetText(text);
            if (!quiet) SetStatus("Copied to clipboard.");
        }
        catch (ExternalException)
        {
            SetStatus("The clipboard is busy (another app is using it). Try again.");
        }
    }

    private void OpenSelectedLink()
    {
        if (SelectedCode is not { IsLink: true } c) return;
        try
        {
            Process.Start(new ProcessStartInfo(c.Text.Trim()) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            SetStatus("Could not open the link: " + ex.Message);
        }
    }

    private void Clear()
    {
        _decodeVersion++;
        var old = _image;
        _image = null;
        _preview.Image = null;
        old?.Dispose();
        _codes = new();
        _pageOf = new();
        ShowCodes();
        UseWaitCursor = false;
        SetStatus("Cleared.");
    }

    private void SetStatus(string text) => _status.Text = text;
}
