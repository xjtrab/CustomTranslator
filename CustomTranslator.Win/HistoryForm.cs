using System.Runtime.InteropServices;

namespace CustomTranslator.Win
{
    public sealed class HistoryForm : Form
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private readonly TranslationHistoryService _historyService;
        private readonly Action<TranslationHistoryItem> _onRestore;
        private ThemePalette _theme;
        private List<TranslationHistoryItem> _filteredItems = new();

        private Panel headerPanel = null!;
        private Label lblTitle = null!;
        private Label lblCount = null!;
        private RoundedButton btnClearAll = null!;

        private RoundedCardPanel searchCard = null!;
        private TextBox txtSearch = null!;

        private RoundedCardPanel listCard = null!;
        private ListBox lstHistory = null!;
        private Label lblEmpty = null!;

        private RoundedCardPanel previewCard = null!;
        private Label lblPreviewMeta = null!;
        private Label lblSourceTitle = null!;
        private RichTextBox rtbSource = null!;
        private Label lblTargetTitle = null!;
        private RichTextBox rtbTarget = null!;
        private RoundedButton btnRestore = null!;
        private RoundedButton btnCopy = null!;
        private RoundedButton btnDelete = null!;

        public HistoryForm(
            TranslationHistoryService historyService,
            ThemePalette theme,
            Action<TranslationHistoryItem> onRestore)
        {
            _historyService = historyService;
            _theme = theme;
            _onRestore = onRestore;

            Text = "翻译历史";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(760, 540);
            MinimumSize = new Size(580, 420);
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            KeyPreview = true;
            ShowInTaskbar = false;

            BuildUI();
            ApplyTheme(theme);
            RefreshHistory();

            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    Close();
                }
            };
        }

        private void BuildUI()
        {
            SuspendLayout();

            // Header
            headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                Padding = new Padding(16, 10, 16, 8)
            };

            var titleFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent,
                Padding = new Padding(0, 4, 0, 0)
            };

            lblTitle = new Label
            {
                Text = "翻译历史",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
                Margin = new Padding(0, 0, 8, 0)
            };

            lblCount = new Label
            {
                Text = "0 条",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Bold),
                Padding = new Padding(6, 2, 6, 2),
                Margin = new Padding(0, 3, 0, 0)
            };

            titleFlow.Controls.Add(lblTitle);
            titleFlow.Controls.Add(lblCount);

            btnClearAll = new RoundedButton
            {
                Dock = DockStyle.Right,
                Text = "清空历史",
                Width = 84,
                CornerRadius = 7,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular)
            };
            btnClearAll.Click += BtnClearAll_Click;

            headerPanel.Controls.Add(btnClearAll);
            headerPanel.Controls.Add(titleFlow);

            // Search bar row
            var searchHost = new Panel
            {
                Dock = DockStyle.Top,
                Height = 46,
                Padding = new Padding(16, 0, 16, 8),
                BackColor = Color.Transparent
            };

            searchCard = new RoundedCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 8,
                Padding = new Padding(12, 8, 12, 6)
            };

            txtSearch = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 9.8F, FontStyle.Regular),
                PlaceholderText = "搜索原文或译文..."
            };
            txtSearch.TextChanged += (s, e) => RefreshHistory();
            txtSearch.Enter += (s, e) => { searchCard.BorderColor = _theme.CardBorderFocus; searchCard.BorderThickness = 1.5f; };
            txtSearch.Leave += (s, e) => { searchCard.BorderColor = _theme.CardBorder; searchCard.BorderThickness = 1f; };

            searchCard.Controls.Add(txtSearch);
            searchHost.Controls.Add(searchCard);

            // Main content (2 columns)
            var mainGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(16, 0, 16, 14),
                BackColor = Color.Transparent
            };
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46f));
            mainGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54f));
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

            // Left: history list card
            listCard = new RoundedCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 10,
                Padding = new Padding(8),
                Margin = new Padding(0, 0, 8, 0)
            };

            lstHistory = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 56,
                IntegralHeight = false
            };
            lstHistory.DrawItem += LstHistory_DrawItem;
            lstHistory.SelectedIndexChanged += (s, e) => UpdatePreview();
            lstHistory.DoubleClick += (s, e) => RestoreSelected();
            lstHistory.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    RestoreSelected();
                }
                else if (e.KeyCode == Keys.Delete)
                {
                    e.SuppressKeyPress = true;
                    DeleteSelected();
                }
            };

            lblEmpty = new Label
            {
                Dock = DockStyle.Fill,
                Text = "暂无翻译历史",
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Regular),
                Visible = false
            };

            listCard.Controls.Add(lblEmpty);
            listCard.Controls.Add(lstHistory);

            // Right: preview card
            previewCard = new RoundedCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 10,
                Padding = new Padding(14, 12, 14, 12),
                Margin = new Padding(4, 0, 0, 0)
            };

            lblPreviewMeta = new Label
            {
                Dock = DockStyle.Top,
                Height = 22,
                Text = "选择一条记录查看详情",
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular)
            };

            var previewContent = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = Color.Transparent
            };
            previewContent.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            previewContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 22f));
            previewContent.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
            previewContent.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
            previewContent.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

            lblSourceTitle = new Label
            {
                Dock = DockStyle.Fill,
                Text = "原文",
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft
            };

            rtbSource = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                DetectUrls = false,
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 6)
            };

            lblTargetTitle = new Label
            {
                Dock = DockStyle.Fill,
                Text = "译文",
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                TextAlign = ContentAlignment.BottomLeft
            };

            rtbTarget = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                DetectUrls = false,
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 6)
            };

            previewContent.Controls.Add(lblSourceTitle, 0, 0);
            previewContent.Controls.Add(rtbSource, 0, 1);
            previewContent.Controls.Add(lblTargetTitle, 0, 2);
            previewContent.Controls.Add(rtbTarget, 0, 3);

            var actionPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Padding = new Padding(0, 4, 0, 0),
                BackColor = Color.Transparent
            };

            btnRestore = new RoundedButton
            {
                Text = "回填主窗口",
                Size = new Size(94, 30),
                CornerRadius = 7,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Bold),
                Margin = new Padding(0)
            };
            btnRestore.Click += (s, e) => RestoreSelected();

            btnCopy = new RoundedButton
            {
                Text = "复制译文",
                Size = new Size(78, 30),
                CornerRadius = 7,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular),
                Margin = new Padding(0, 0, 8, 0)
            };
            btnCopy.Click += BtnCopy_Click;

            btnDelete = new RoundedButton
            {
                Text = "删除",
                Size = new Size(60, 30),
                CornerRadius = 7,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular),
                Margin = new Padding(0, 0, 8, 0)
            };
            btnDelete.Click += (s, e) => DeleteSelected();

            actionPanel.Controls.Add(btnRestore);
            actionPanel.Controls.Add(btnCopy);
            actionPanel.Controls.Add(btnDelete);

            previewCard.Controls.Add(previewContent);
            previewCard.Controls.Add(actionPanel);
            previewCard.Controls.Add(lblPreviewMeta);

            mainGrid.Controls.Add(listCard, 0, 0);
            mainGrid.Controls.Add(previewCard, 1, 0);

            Controls.Add(mainGrid);
            Controls.Add(searchHost);
            Controls.Add(headerPanel);

            ResumeLayout(false);
        }

        public void ApplyTheme(ThemePalette theme)
        {
            _theme = theme;

            BackColor = theme.WindowBg;
            ForeColor = theme.TextPrimary;

            headerPanel.BackColor = theme.WindowBg;
            lblTitle.ForeColor = theme.TextPrimary;
            lblCount.BackColor = theme.BadgeBg;
            lblCount.ForeColor = theme.BadgeText;

            StyleSecondaryButton(btnClearAll, theme);

            searchCard.FillColor = theme.CardBg;
            searchCard.BorderColor = theme.CardBorder;
            txtSearch.BackColor = theme.CardBg;
            txtSearch.ForeColor = theme.TextPrimary;

            listCard.FillColor = theme.CardBg;
            listCard.BorderColor = theme.CardBorder;
            lstHistory.BackColor = theme.CardBg;
            lstHistory.ForeColor = theme.TextPrimary;
            lblEmpty.BackColor = theme.CardBg;
            lblEmpty.ForeColor = theme.TextMuted;

            previewCard.FillColor = theme.CardBg;
            previewCard.BorderColor = theme.CardBorder;
            lblPreviewMeta.ForeColor = theme.TextMuted;
            lblSourceTitle.ForeColor = theme.TextPrimary;
            lblTargetTitle.ForeColor = theme.TextPrimary;
            rtbSource.BackColor = theme.CardBg;
            rtbSource.ForeColor = theme.TextPrimary;
            rtbTarget.BackColor = theme.CardBg;
            rtbTarget.ForeColor = theme.TextPrimary;

            btnRestore.NormalColor = theme.Primary;
            btnRestore.HoverColor = theme.PrimaryHover;
            btnRestore.ForeColor = theme.PrimaryText;
            btnRestore.BorderColor = Color.Transparent;

            StyleSecondaryButton(btnCopy, theme);
            StyleSecondaryButton(btnDelete, theme);

            try
            {
                int darkAttr = theme.IsDark ? 1 : 0;
                DwmSetWindowAttribute(Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkAttr, sizeof(int));
            }
            catch
            {
                // Older Windows builds ignore this DWM attribute
            }

            Invalidate(true);
        }

        private static void StyleSecondaryButton(RoundedButton btn, ThemePalette t)
        {
            btn.NormalColor = t.SecondaryBg;
            btn.HoverColor = t.SecondaryHover;
            btn.BorderColor = t.SecondaryBorder;
            btn.ForeColor = t.TextPrimary;
            btn.Invalidate();
        }

        public void RefreshHistory()
        {
            if (IsDisposed) return;

            string? selectedId = GetSelectedItem()?.Id;
            _filteredItems = _historyService.Search(txtSearch.Text).ToList();

            lstHistory.BeginUpdate();
            lstHistory.Items.Clear();
            foreach (var item in _filteredItems)
            {
                lstHistory.Items.Add(item);
            }
            lstHistory.EndUpdate();

            lblCount.Text = $"{_filteredItems.Count} 条";
            bool isEmpty = _filteredItems.Count == 0;
            lblEmpty.Text = string.IsNullOrWhiteSpace(txtSearch.Text) ? "暂无翻译历史" : "未找到匹配的记录";
            lblEmpty.Visible = isEmpty;
            lstHistory.Visible = !isEmpty;

            if (!isEmpty)
            {
                int idx = selectedId != null
                    ? _filteredItems.FindIndex(x => string.Equals(x.Id, selectedId, StringComparison.Ordinal))
                    : 0;
                lstHistory.SelectedIndex = idx >= 0 ? idx : 0;
            }

            UpdatePreview();
        }

        private TranslationHistoryItem? GetSelectedItem()
        {
            return lstHistory.SelectedItem as TranslationHistoryItem;
        }

        private void UpdatePreview()
        {
            var item = GetSelectedItem();
            bool hasItem = item != null;

            btnRestore.Enabled = hasItem;
            btnCopy.Enabled = hasItem;
            btnDelete.Enabled = hasItem;
            btnClearAll.Enabled = _historyService.GetAll().Count > 0;

            if (item == null)
            {
                lblPreviewMeta.Text = "选择一条记录查看详情";
                rtbSource.Text = string.Empty;
                rtbTarget.Text = string.Empty;
                return;
            }

            string dir = FormatDirection(item);
            string time = item.Timestamp.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            lblPreviewMeta.Text = $"{dir}  ·  {time}  ·  {item.LatencyMs} ms";
            rtbSource.Text = item.SourceText;
            rtbTarget.Text = item.TranslatedText;
        }

        private void RestoreSelected()
        {
            var item = GetSelectedItem();
            if (item == null) return;
            _onRestore(item);
        }

        private void DeleteSelected()
        {
            var item = GetSelectedItem();
            if (item == null) return;
            _historyService.Delete(item.Id);
            RefreshHistory();
        }

        private async void BtnCopy_Click(object? sender, EventArgs e)
        {
            var item = GetSelectedItem();
            if (item == null || string.IsNullOrWhiteSpace(item.TranslatedText)) return;
            try
            {
                Clipboard.SetText(item.TranslatedText);
                string oldText = btnCopy.Text;
                btnCopy.Text = "已复制 ✓";
                btnCopy.ForeColor = _theme.SuccessText;
                await Task.Delay(1200);
                if (!IsDisposed)
                {
                    btnCopy.Text = oldText;
                    btnCopy.ForeColor = _theme.TextPrimary;
                }
            }
            catch
            {
                // Ignore clipboard lock errors
            }
        }

        private void BtnClearAll_Click(object? sender, EventArgs e)
        {
            if (_historyService.GetAll().Count == 0) return;

            var confirm = MessageBox.Show(
                "确定要清空全部翻译历史记录吗？",
                "清空翻译历史",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm != DialogResult.Yes) return;

            _historyService.Clear();
            RefreshHistory();
        }

        private void LstHistory_DrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _filteredItems.Count) return;

            var item = _filteredItems[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            Color bg = selected ? _theme.BadgeBg : _theme.CardBg;
            using var bgBrush = new SolidBrush(bg);
            e.Graphics.FillRectangle(bgBrush, e.Bounds);

            var topRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 6, e.Bounds.Width - 16, 18);
            var midRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 24, e.Bounds.Width - 16, 15);
            var botRect = new Rectangle(e.Bounds.X + 8, e.Bounds.Y + 39, e.Bounds.Width - 16, 15);

            string meta = $"{FormatDirection(item)}  ·  {item.Timestamp.ToLocalTime():MM-dd HH:mm}";
            string srcPreview = item.SourceText.Replace("\r", " ").Replace("\n", " ");
            string dstPreview = item.TranslatedText.Replace("\r", " ").Replace("\n", " ");

            using var metaFont = new Font("Microsoft YaHei UI", 7.8F, FontStyle.Bold);
            using var srcFont = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular);
            using var dstFont = new Font("Microsoft YaHei UI", 8.3F, FontStyle.Regular);

            TextRenderer.DrawText(
                e.Graphics,
                meta,
                metaFont,
                topRect,
                selected ? _theme.BadgeText : _theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(
                e.Graphics,
                srcPreview,
                srcFont,
                midRect,
                _theme.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(
                e.Graphics,
                dstPreview,
                dstFont,
                botRect,
                _theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

            using var sepPen = new Pen(_theme.CardBorder, 1f);
            e.Graphics.DrawLine(sepPen, e.Bounds.X + 6, e.Bounds.Bottom - 1, e.Bounds.Right - 6, e.Bounds.Bottom - 1);
        }

        private static string FormatDirection(TranslationHistoryItem item)
        {
            return string.Equals(item.FromLang, "zh-Hans", StringComparison.OrdinalIgnoreCase)
                ? "中 → 英"
                : "英 → 中";
        }
    }
}
