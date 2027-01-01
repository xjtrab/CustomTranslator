using AzureCognitive;
using OpenAI_API;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace CustomTranslator.Win
{
    public partial class Main : Form
    {
        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

        private static readonly HttpClient sharedHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        private static bool ChinseToEnglish = false;
        private string azureEndpoint = "https://api.cognitive.microsofttranslator.com";
        private string azureSubscriptionKey = "6ce115202ae949d39a36fe506777b502";
        private string azureRegion = "eastasia";
        private string updateManifestUrl = UpdateService.DefaultPrimaryManifestUrl;
        private string historyApiUrl = "https://moyouok.com/customtranslator-api";
        private string historyApiKey = "f1909e130653717154961ffe0bf2648963dcbaa4f9fd2c74";
        private string customApiUrl = string.Empty;
        private string? OpenAIKey = Environment.GetEnvironmentVariable("OpenAIKey")
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        private KeyboardHook? k_hook;
        private string currentKey = string.Empty;
        private DateTime currentTime = DateTime.UtcNow;
        private OpenAIAPI? openAIAPI = null;
        private bool isUpdating = false;
        private bool isDarkMode = false;
        private bool isAlwaysOnTop = false;
        private bool isTranslating = false;
        private int translateRequestSeq = 0;
        private readonly TranslationHistoryService historyService = new TranslationHistoryService();
        private HistoryForm? historyForm = null;

        private ThemePalette CurrentTheme => isDarkMode ? ThemePalette.Dark : ThemePalette.Light;

        // UI Controls
        private Panel headerPanel = null!;
        private Label lblAppTitle = null!;
        private Label lblVersionBadge = null!;
        private RoundedButton btnSwitch = null!;
        private RoundedButton btnHistory = null!;
        private RoundedButton btnTopMost = null!;
        private RoundedButton btnTheme = null!;

        private TableLayoutPanel contentLayout = null!;

        private RoundedCardPanel sourceCard = null!;
        private Label lab1 = null!;
        private Label lblCharCount = null!;
        private RoundedButton btnClear = null!;
        private RoundedButton btnPasteCommit = null!;
        private RichTextBox richTextBox1 = null!;

        private Panel actionBar = null!;
        private RoundedButton btnSubmit = null!;
        private Label lblShortcutHint = null!;

        private RoundedCardPanel targetCard = null!;
        private Label lab2 = null!;
        private Label lblLatency = null!;
        private RoundedButton btnCopyResult = null!;
        private RichTextBox richTextBox2 = null!;

        private RoundedCardPanel aiCard = null!;
        private Label lblAiTitle = null!;
        private Label lblAiHint = null!;
        private RichTextBox richTextBox3 = null!;

        private Panel statusBar = null!;
        private RoundedButton btnCheckUpdate = null!;
        private Label lblUpdateStatus = null!;
        private Label lblModeBadge = null!;

        public Main()
        {
            LoadLocalSettings();
            InitializeComponent();
            BuildModernUI();
            ApplyTheme();

            this.Text = $"CustomTranslator v{UpdateService.GetCurrentVersionString()}";

            try
            {
                k_hook = new KeyboardHook();
                k_hook.KeyDownEvent += new KeyEventHandler(hook_KeyDown);
                k_hook.Start();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"KeyboardHook init failed: {ex.Message}");
            }

            if (!string.IsNullOrWhiteSpace(OpenAIKey))
            {
                openAIAPI = new OpenAIAPI(OpenAIKey);
                lblAiHint.Text = "已启用 · 翻译时同步生成 AI 回答";
            }
            else
            {
                lblAiHint.Text = "未配置 · 可在 appsettings.json 填写 OpenAIKey 启用";
            }

            this.Shown += Main_Shown;
            this.FormClosing += Main_FormClosing;
        }

        private void BuildModernUI()
        {
            this.SuspendLayout();
            this.Padding = new Padding(0);

            // ========== Top Header Bar ==========
            headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                Padding = new Padding(18, 10, 18, 10)
            };

            var titleFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, 4, 0, 0),
                BackColor = Color.Transparent
            };

            lblAppTitle = new Label
            {
                Text = "CustomTranslator",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 12.5F, FontStyle.Bold),
                Margin = new Padding(0, 0, 8, 0)
            };

            lblVersionBadge = new Label
            {
                Text = $"v{UpdateService.GetCurrentVersionString()}",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.2F, FontStyle.Bold),
                Padding = new Padding(6, 2, 6, 2),
                Margin = new Padding(0, 3, 0, 0)
            };

            titleFlow.Controls.Add(lblAppTitle);
            titleFlow.Controls.Add(lblVersionBadge);

            var headerActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Padding = new Padding(0, 1, 0, 0),
                BackColor = Color.Transparent
            };

            btnSwitch = new RoundedButton
            {
                Text = "English ⇄ 中文",
                Size = new Size(126, 32),
                CornerRadius = 8,
                Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                Margin = new Padding(0, 0, 8, 0)
            };
            btnSwitch.Click += btnSwitch_Click;

            btnHistory = new RoundedButton
            {
                Text = "历史",
                Size = new Size(58, 32),
                CornerRadius = 8,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular),
                Margin = new Padding(0, 0, 8, 0)
            };
            btnHistory.Click += btnHistory_Click;

            btnTopMost = new RoundedButton
            {
                Text = "置顶",
                Size = new Size(58, 32),
                CornerRadius = 8,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular),
                Margin = new Padding(0, 0, 8, 0)
            };
            btnTopMost.Click += btnTopMost_Click;

            btnTheme = new RoundedButton
            {
                Text = "深色",
                Size = new Size(58, 32),
                CornerRadius = 8,
                Font = new Font("Microsoft YaHei UI", 8.8F, FontStyle.Regular),
                Margin = new Padding(0)
            };
            btnTheme.Click += btnTheme_Click;

            headerActions.Controls.Add(btnSwitch);
            headerActions.Controls.Add(btnHistory);
            headerActions.Controls.Add(btnTopMost);
            headerActions.Controls.Add(btnTheme);

            headerPanel.Controls.Add(headerActions);
            headerPanel.Controls.Add(titleFlow);

            // ========== Bottom Status Bar ==========
            statusBar = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                Padding = new Padding(18, 7, 18, 7)
            };

            var statusLeft = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = Color.Transparent
            };

            btnCheckUpdate = new RoundedButton
            {
                Text = "检查更新",
                Size = new Size(80, 26),
                CornerRadius = 6,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(0, 0, 10, 0)
            };
            btnCheckUpdate.Click += btnCheckUpdate_Click;

            lblUpdateStatus = new Label
            {
                Text = string.Empty,
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(0, 5, 0, 0)
            };

            statusLeft.Controls.Add(btnCheckUpdate);
            statusLeft.Controls.Add(lblUpdateStatus);

            lblModeBadge = new Label
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Padding = new Padding(0, 5, 0, 0),
                Text = string.IsNullOrWhiteSpace(customApiUrl)
                    ? $"Azure 直连 · {azureRegion}"
                    : "自定义后端 API"
            };

            statusBar.Controls.Add(lblModeBadge);
            statusBar.Controls.Add(statusLeft);

            // ========== Main Content Grid ==========
            contentLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(18, 2, 18, 12),
                BackColor = Color.Transparent
            };
            contentLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));   // Source Card
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48f));  // Action Row
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 36f));   // Target Card
            contentLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 28f));   // AI Card

            // --- Source Card ---
            sourceCard = new RoundedCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 12,
                Padding = new Padding(14, 10, 14, 12),
                Margin = new Padding(0)
            };

            var sourceHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 30,
                BackColor = Color.Transparent
            };

            var sourceTitleFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent
            };

            lab1 = new Label
            {
                Text = "原文 · English",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold),
                Margin = new Padding(0, 3, 10, 0)
            };

            lblCharCount = new Label
            {
                Text = "0 字符",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 0)
            };

            sourceTitleFlow.Controls.Add(lab1);
            sourceTitleFlow.Controls.Add(lblCharCount);

            var sourceActions = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent
            };

            btnPasteCommit = new RoundedButton
            {
                Text = "粘贴翻译",
                Size = new Size(76, 26),
                CornerRadius = 6,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(0, 0, 6, 0)
            };
            btnPasteCommit.Click += btnPasteCommit_Click;

            btnClear = new RoundedButton
            {
                Text = "清空",
                Size = new Size(52, 26),
                CornerRadius = 6,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(0)
            };
            btnClear.Click += btnClear_Click;

            sourceActions.Controls.Add(btnPasteCommit);
            sourceActions.Controls.Add(btnClear);

            sourceHeader.Controls.Add(sourceActions);
            sourceHeader.Controls.Add(sourceTitleFlow);

            richTextBox1 = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Regular),
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = false,
                Text = string.Empty
            };
            richTextBox1.TextChanged += (s, e) =>
            {
                lblCharCount.Text = $"{richTextBox1.TextLength} 字符";
            };
            richTextBox1.Enter += (s, e) => { sourceCard.BorderColor = CurrentTheme.CardBorderFocus; sourceCard.BorderThickness = 1.5f; };
            richTextBox1.Leave += (s, e) => { sourceCard.BorderColor = CurrentTheme.CardBorder; sourceCard.BorderThickness = 1f; };
            richTextBox1.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && e.Control)
                {
                    e.SuppressKeyPress = true;
                    GetResultAsync();
                }
            };

            var sourceTextPad = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Color.Transparent
            };
            sourceTextPad.Controls.Add(richTextBox1);

            sourceCard.Controls.Add(sourceTextPad);
            sourceCard.Controls.Add(sourceHeader);

            // --- Action Bar ---
            actionBar = new Panel
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0),
                Padding = new Padding(0, 6, 0, 6),
                BackColor = Color.Transparent
            };

            lblShortcutHint = new Label
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                Text = "快捷划词：任意软件 0.5 秒内双击 Ctrl+C   ·   窗口内 Ctrl+Enter 翻译",
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Padding = new Padding(2, 9, 0, 0)
            };

            btnSubmit = new RoundedButton
            {
                Dock = DockStyle.Right,
                Text = "立即翻译",
                Width = 118,
                CornerRadius = 8,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold)
            };
            btnSubmit.Click += btnSubmit_Click;

            actionBar.Controls.Add(lblShortcutHint);
            actionBar.Controls.Add(btnSubmit);

            // --- Target Card ---
            targetCard = new RoundedCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 12,
                Padding = new Padding(14, 10, 14, 12),
                Margin = new Padding(0, 0, 0, 10)
            };

            var targetHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 30,
                BackColor = Color.Transparent
            };

            var targetTitleFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                BackColor = Color.Transparent
            };

            lab2 = new Label
            {
                Text = "译文 · 中文",
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9.5F, FontStyle.Bold),
                Margin = new Padding(0, 3, 10, 0)
            };

            lblLatency = new Label
            {
                Text = string.Empty,
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular),
                Margin = new Padding(0, 4, 0, 0)
            };

            targetTitleFlow.Controls.Add(lab2);
            targetTitleFlow.Controls.Add(lblLatency);

            btnCopyResult = new RoundedButton
            {
                Dock = DockStyle.Right,
                Text = "复制译文",
                Width = 78,
                Height = 26,
                CornerRadius = 6,
                Font = new Font("Microsoft YaHei UI", 8.5F, FontStyle.Regular)
            };
            btnCopyResult.Click += btnCopyResult_Click;

            targetHeader.Controls.Add(btnCopyResult);
            targetHeader.Controls.Add(targetTitleFlow);

            richTextBox2 = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Regular),
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = false,
                Text = string.Empty
            };

            var targetTextPad = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 6, 0, 0),
                BackColor = Color.Transparent
            };
            targetTextPad.Controls.Add(richTextBox2);

            targetCard.Controls.Add(targetTextPad);
            targetCard.Controls.Add(targetHeader);

            // --- AI / OpenAI Card ---
            aiCard = new RoundedCardPanel
            {
                Dock = DockStyle.Fill,
                CornerRadius = 12,
                Padding = new Padding(14, 10, 14, 10),
                Margin = new Padding(0)
            };

            var aiHeader = new Panel
            {
                Dock = DockStyle.Top,
                Height = 24,
                BackColor = Color.Transparent
            };

            lblAiTitle = new Label
            {
                Text = "AI 扩展回答",
                Dock = DockStyle.Left,
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 9.2F, FontStyle.Bold),
                Padding = new Padding(0, 2, 0, 0)
            };

            lblAiHint = new Label
            {
                Text = string.Empty,
                Dock = DockStyle.Right,
                AutoSize = true,
                Font = new Font("Microsoft YaHei UI", 8.2F, FontStyle.Regular),
                Padding = new Padding(0, 3, 0, 0)
            };

            aiHeader.Controls.Add(lblAiHint);
            aiHeader.Controls.Add(lblAiTitle);

            richTextBox3 = new RichTextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                ReadOnly = true,
                Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Regular),
                ScrollBars = RichTextBoxScrollBars.Vertical,
                DetectUrls = false,
                Text = string.Empty
            };

            var aiTextPad = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(0, 4, 0, 0),
                BackColor = Color.Transparent
            };
            aiTextPad.Controls.Add(richTextBox3);

            aiCard.Controls.Add(aiTextPad);
            aiCard.Controls.Add(aiHeader);

            contentLayout.Controls.Add(sourceCard, 0, 0);
            contentLayout.Controls.Add(actionBar, 0, 1);
            contentLayout.Controls.Add(targetCard, 0, 2);
            contentLayout.Controls.Add(aiCard, 0, 3);

            this.Controls.Add(contentLayout);
            this.Controls.Add(headerPanel);
            this.Controls.Add(statusBar);

            this.ResumeLayout(false);
        }

        private void ApplyTheme()
        {
            var t = CurrentTheme;
            this.BackColor = t.WindowBg;
            this.ForeColor = t.TextPrimary;

            headerPanel.BackColor = t.WindowBg;
            lblAppTitle.ForeColor = t.TextPrimary;
            lblVersionBadge.BackColor = t.BadgeBg;
            lblVersionBadge.ForeColor = t.BadgeText;

            StyleSecondaryButton(btnSwitch, t);
            btnSwitch.NormalColor = t.BadgeBg;
            btnSwitch.ForeColor = t.BadgeText;
            btnSwitch.BorderColor = t.CardBorder;

            StyleSecondaryButton(btnHistory, t);

            StyleSecondaryButton(btnTopMost, t);
            if (isAlwaysOnTop)
            {
                btnTopMost.NormalColor = t.BadgeBg;
                btnTopMost.ForeColor = t.BadgeText;
                btnTopMost.BorderColor = t.Primary;
            }

            StyleSecondaryButton(btnTheme, t);
            btnTheme.Text = isDarkMode ? "浅色" : "深色";

            StyleCard(sourceCard, t);
            StyleCard(targetCard, t);
            StyleCard(aiCard, t);

            lab1.ForeColor = t.TextPrimary;
            lblCharCount.ForeColor = t.TextMuted;
            StyleSecondaryButton(btnPasteCommit, t);
            StyleSecondaryButton(btnClear, t);
            StyleTextBox(richTextBox1, t);

            lblShortcutHint.ForeColor = t.TextMuted;
            btnSubmit.NormalColor = t.Primary;
            btnSubmit.HoverColor = t.PrimaryHover;
            btnSubmit.ForeColor = t.PrimaryText;
            btnSubmit.BorderColor = Color.Transparent;

            lab2.ForeColor = t.TextPrimary;
            lblLatency.ForeColor = t.TextMuted;
            StyleSecondaryButton(btnCopyResult, t);
            StyleTextBox(richTextBox2, t);

            lblAiTitle.ForeColor = t.TextPrimary;
            lblAiHint.ForeColor = t.TextMuted;
            StyleTextBox(richTextBox3, t);

            statusBar.BackColor = t.StatusBarBg;
            StyleSecondaryButton(btnCheckUpdate, t);
            lblUpdateStatus.ForeColor = t.TextMuted;
            lblModeBadge.ForeColor = t.TextMuted;

            try
            {
                int darkAttr = isDarkMode ? 1 : 0;
                DwmSetWindowAttribute(this.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref darkAttr, sizeof(int));
            }
            catch
            {
                // Older Windows builds ignore this DWM attribute
            }

            this.Invalidate(true);
            historyForm?.ApplyTheme(t);
        }

        private static void StyleCard(RoundedCardPanel card, ThemePalette t)
        {
            card.FillColor = t.CardBg;
            card.BorderColor = t.CardBorder;
            card.Invalidate();
        }

        private static void StyleSecondaryButton(RoundedButton btn, ThemePalette t)
        {
            btn.NormalColor = t.SecondaryBg;
            btn.HoverColor = t.SecondaryHover;
            btn.BorderColor = t.SecondaryBorder;
            btn.ForeColor = t.TextPrimary;
            btn.Invalidate();
        }

        private static void StyleTextBox(RichTextBox box, ThemePalette t)
        {
            box.BackColor = t.CardBg;
            box.ForeColor = t.TextPrimary;
        }

        private void btnHistory_Click(object? sender, EventArgs e)
        {
            if (historyForm != null && !historyForm.IsDisposed)
            {
                historyForm.RefreshHistory();
                if (historyForm.WindowState == FormWindowState.Minimized)
                {
                    historyForm.WindowState = FormWindowState.Normal;
                }
                historyForm.Activate();
                return;
            }

            historyForm = new HistoryForm(historyService, CurrentTheme, LoadHistoryItem);
            historyForm.FormClosed += (s, args) => historyForm = null;
            historyForm.Show(this);
        }

        private void LoadHistoryItem(TranslationHistoryItem item)
        {
            ChinseToEnglish = string.Equals(item.FromLang, "zh-Hans", StringComparison.OrdinalIgnoreCase);
            btnSwitch.Text = ChinseToEnglish ? "中文 ⇄ English" : "English ⇄ 中文";
            lab1.Text = ChinseToEnglish ? "原文 · 中文" : "原文 · English";
            lab2.Text = ChinseToEnglish ? "译文 · English" : "译文 · 中文";

            richTextBox1.Text = item.SourceText;
            richTextBox2.Text = item.TranslatedText;
            lblLatency.Text = item.LatencyMs > 0 ? $"{item.LatencyMs} ms (历史)" : "历史记录";

            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            this.Activate();
        }

        private void btnTopMost_Click(object? sender, EventArgs e)
        {
            isAlwaysOnTop = !isAlwaysOnTop;
            this.TopMost = isAlwaysOnTop;
            btnTopMost.Text = isAlwaysOnTop ? "已置顶" : "置顶";
            ApplyTheme();
        }

        private void btnTheme_Click(object? sender, EventArgs e)
        {
            isDarkMode = !isDarkMode;
            ApplyTheme();
        }

        private void btnClear_Click(object? sender, EventArgs e)
        {
            richTextBox1.Clear();
            richTextBox2.Clear();
            richTextBox3.Clear();
            lblLatency.Text = string.Empty;
            richTextBox1.Focus();
        }

        private async void btnCopyResult_Click(object? sender, EventArgs e)
        {
            string text = richTextBox2.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }
            try
            {
                Clipboard.SetText(text);
                string oldText = btnCopyResult.Text;
                btnCopyResult.Text = "已复制 ✓";
                btnCopyResult.ForeColor = CurrentTheme.SuccessText;
                await Task.Delay(1400);
                if (!this.IsDisposed)
                {
                    btnCopyResult.Text = oldText;
                    btnCopyResult.ForeColor = CurrentTheme.TextPrimary;
                }
            }
            catch
            {
                // Ignore clipboard lock errors
            }
        }

        private async void Main_Shown(object? sender, EventArgs e)
        {
            _ = historyService.SyncAllToRemoteAsync();
            await Task.Delay(1200);
            await CheckAndPromptUpdateAsync(isManual: false);
        }

        private async void btnCheckUpdate_Click(object? sender, EventArgs e)
        {
            await CheckAndPromptUpdateAsync(isManual: true);
        }

        private async Task CheckAndPromptUpdateAsync(bool isManual)
        {
            if (isUpdating || this.IsDisposed)
            {
                return;
            }

            try
            {
                if (isManual)
                {
                    btnCheckUpdate.Enabled = false;
                    lblUpdateStatus.Text = "正在检查更新...";
                }

                var check = await UpdateService.CheckForUpdateAsync(updateManifestUrl);
                if (this.IsDisposed) return;

                if (!string.IsNullOrWhiteSpace(check.ErrorMessage))
                {
                    lblUpdateStatus.Text = string.Empty;
                    if (isManual)
                    {
                        MessageBox.Show(
                            $"检查更新失败：{check.ErrorMessage}",
                            "在线升级",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                    }
                    return;
                }

                if (!check.HasUpdate || check.Manifest == null)
                {
                    lblUpdateStatus.Text = isManual ? $"已是最新版 v{UpdateService.GetCurrentVersionString()}" : string.Empty;
                    if (isManual)
                    {
                        MessageBox.Show(
                            $"当前已是最新版本 (v{UpdateService.GetCurrentVersionString()})。",
                            "在线升级",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    }
                    return;
                }

                lblUpdateStatus.Text = $"发现新版本 v{check.Manifest.version}";
                lblUpdateStatus.ForeColor = CurrentTheme.Primary;
                string notes = string.IsNullOrWhiteSpace(check.Manifest.releaseNotes)
                    ? "包含功能优化与问题修复。"
                    : check.Manifest.releaseNotes;

                var confirm = MessageBox.Show(
                    $"发现新版本 v{check.Manifest.version}（当前版本 v{UpdateService.GetCurrentVersionString()}）：\n\n{notes}\n\n是否立即一键下载并重启升级？（本地 appsettings.json 配置会自动保留）",
                    "发现在线更新",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);

                if (confirm != DialogResult.Yes)
                {
                    return;
                }

                isUpdating = true;
                btnCheckUpdate.Enabled = false;

                var progress = new Progress<string>(msg =>
                {
                    if (!this.IsDisposed)
                    {
                        lblUpdateStatus.Text = msg;
                    }
                });

                await UpdateService.DownloadAndApplyUpdateAsync(check.Manifest, progress);

                try
                {
                    k_hook?.Stop(false);
                }
                catch
                {
                    // Ignore hook unhook errors on restart
                }

                Application.Exit();
            }
            catch (Exception ex)
            {
                isUpdating = false;
                if (!this.IsDisposed)
                {
                    lblUpdateStatus.Text = "升级失败";
                    MessageBox.Show(
                        $"在线升级失败：{ex.Message}",
                        "在线升级错误",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (!isUpdating && !this.IsDisposed)
                {
                    btnCheckUpdate.Enabled = true;
                }
            }
        }

        private void LoadLocalSettings()
        {
            try
            {
                string configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
                if (File.Exists(configPath))
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(configPath));
                    var root = doc.RootElement;

                    if (root.TryGetProperty("AzureTranslator", out var azureSection))
                    {
                        if (azureSection.TryGetProperty("Endpoint", out var ep) && !string.IsNullOrWhiteSpace(ep.GetString()))
                            azureEndpoint = ep.GetString()!;
                        if (azureSection.TryGetProperty("SubscriptionKey", out var sk) && !string.IsNullOrWhiteSpace(sk.GetString()))
                            azureSubscriptionKey = sk.GetString()!;
                        if (azureSection.TryGetProperty("Region", out var rg) && !string.IsNullOrWhiteSpace(rg.GetString()))
                            azureRegion = rg.GetString()!;
                    }

                    if (root.TryGetProperty("UpdateManifestUrl", out var updProp) && !string.IsNullOrWhiteSpace(updProp.GetString()))
                        updateManifestUrl = updProp.GetString()!;

                    if (root.TryGetProperty("HistoryApiUrl", out var histUrlProp) && !string.IsNullOrWhiteSpace(histUrlProp.GetString()))
                        historyApiUrl = histUrlProp.GetString()!;

                    if (root.TryGetProperty("HistoryApiKey", out var histKeyProp) && !string.IsNullOrWhiteSpace(histKeyProp.GetString()))
                        historyApiKey = histKeyProp.GetString()!;

                    if (root.TryGetProperty("CustomApiUrl", out var apiProp) && !string.IsNullOrWhiteSpace(apiProp.GetString()))
                        customApiUrl = apiProp.GetString()!;

                    if (root.TryGetProperty("OpenAIKey", out var aiProp) && !string.IsNullOrWhiteSpace(aiProp.GetString()))
                        OpenAIKey = aiProp.GetString()!;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to load appsettings.json: {ex.Message}");
            }

            var envAzureKey = Environment.GetEnvironmentVariable("AZURE_TRANSLATOR_KEY");
            if (!string.IsNullOrWhiteSpace(envAzureKey))
                azureSubscriptionKey = envAzureKey;

            var envAzureRegion = Environment.GetEnvironmentVariable("AZURE_TRANSLATOR_REGION");
            if (!string.IsNullOrWhiteSpace(envAzureRegion))
                azureRegion = envAzureRegion;

            var envHistoryUrl = Environment.GetEnvironmentVariable("HISTORY_API_URL");
            if (!string.IsNullOrWhiteSpace(envHistoryUrl))
                historyApiUrl = envHistoryUrl;

            var envHistoryKey = Environment.GetEnvironmentVariable("HISTORY_API_KEY");
            if (!string.IsNullOrWhiteSpace(envHistoryKey))
                historyApiKey = envHistoryKey;

            historyService.ConfigureRemote(historyApiUrl, historyApiKey);
        }

        private void Main_FormClosing(object? sender, FormClosingEventArgs e)
        {
            try
            {
                k_hook?.Stop(false);
            }
            catch
            {
                // Ignore hook cleanup errors on exit
            }
        }

        private void hook_KeyDown(object? sender, KeyEventArgs e)
        {
            if (e.KeyValue == (int)Keys.C && (Control.ModifierKeys & Keys.Control) == Keys.Control)
            {
                if (currentKey == Keys.C.ToString() + Keys.Control.ToString() && (DateTime.UtcNow - currentTime).TotalMilliseconds < 500)
                {
                    BeginInvoke(new MethodInvoker(() =>
                    {
                        btnPasteCommit_Click(this, EventArgs.Empty);
                        if (this.WindowState == FormWindowState.Minimized)
                        {
                            this.WindowState = FormWindowState.Normal;
                        }
                        this.Activate();
                    }));
                }
                currentKey = Keys.C.ToString() + Keys.Control.ToString();
                currentTime = DateTime.UtcNow;
            }
        }

        private void btnSwitch_Click(object? sender, EventArgs e)
        {
            ChinseToEnglish = !ChinseToEnglish;
            btnSwitch.Text = ChinseToEnglish ? "中文 ⇄ English" : "English ⇄ 中文";
            lab1.Text = ChinseToEnglish ? "原文 · 中文" : "原文 · English";
            lab2.Text = ChinseToEnglish ? "译文 · English" : "译文 · 中文";
            if (!string.IsNullOrWhiteSpace(richTextBox1.Text))
            {
                GetResultAsync();
            }
        }

        private void btnSubmit_Click(object? sender, EventArgs e)
        {
            GetResultAsync();
        }

        private async void GetResultAsync()
        {
            string inputText = richTextBox1.Text.Trim();
            if (string.IsNullOrWhiteSpace(inputText))
            {
                return;
            }

            string fromLang = ChinseToEnglish ? "zh-Hans" : "en";
            string toLang = ChinseToEnglish ? "en" : "zh-Hans";
            int seq = Interlocked.Increment(ref translateRequestSeq);
            isTranslating = true;
            btnSubmit.Enabled = false;
            btnSubmit.Text = "翻译中...";
            lblLatency.Text = "请求中...";

            var sw = Stopwatch.StartNew();
            try
            {
                var (translated, isSuccess) = await Task.Run(() => FetchAzureTranslation(inputText, fromLang, toLang));
                sw.Stop();
                if (!this.IsDisposed && seq == translateRequestSeq)
                {
                    richTextBox2.Text = translated;
                    lblLatency.Text = $"{sw.ElapsedMilliseconds} ms";

                    if (isSuccess && !string.IsNullOrWhiteSpace(translated))
                    {
                        long elapsedMs = sw.ElapsedMilliseconds;
                        _ = Task.Run(() =>
                        {
                            historyService.AddOrUpdate(fromLang, toLang, inputText, translated, elapsedMs);
                            if (!this.IsDisposed && historyForm != null && !historyForm.IsDisposed)
                            {
                                try
                                {
                                    BeginInvoke(new MethodInvoker(() => historyForm?.RefreshHistory()));
                                }
                                catch
                                {
                                    // Ignore if window is closing
                                }
                            }
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                if (!this.IsDisposed && seq == translateRequestSeq)
                {
                    richTextBox2.Text = $"翻译请求失败: {ex.Message}";
                    lblLatency.Text = "失败";
                }
            }
            finally
            {
                if (!this.IsDisposed && seq == translateRequestSeq)
                {
                    isTranslating = false;
                    btnSubmit.Enabled = true;
                    btnSubmit.Text = "立即翻译";
                }
            }

            if (openAIAPI != null && !this.IsDisposed && seq == translateRequestSeq)
            {
                _ = FetchOpenAIResponseAsync(inputText, seq);
            }
        }

        private (string Text, bool Success) FetchAzureTranslation(string inputText, string fromLang, string toLang)
        {
            string data;
            if (!string.IsNullOrWhiteSpace(customApiUrl))
            {
                bool isZhToEn = string.Equals(fromLang, "zh-Hans", StringComparison.OrdinalIgnoreCase);
                var urlReal = new Uri(string.Format(
                    customApiUrl,
                    Uri.EscapeDataString(inputText),
                    isZhToEn ? "zh-hans" : "en",
                    !isZhToEn ? "zh-hans" : "en",
                    isZhToEn));
                using var response = sharedHttpClient.GetAsync(urlReal).GetAwaiter().GetResult();
                response.EnsureSuccessStatusCode();
                data = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
            else
            {
                string route = $"{azureEndpoint.TrimEnd('/')}/translate?api-version=3.0&from={fromLang}&to={toLang}";
                object[] body = new object[] { new { Text = inputText } };
                string requestBody = JsonSerializer.Serialize(body);

                using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(route))
                {
                    Content = new StringContent(requestBody, Encoding.UTF8, "application/json")
                };
                request.Headers.Add("Ocp-Apim-Subscription-Key", azureSubscriptionKey);
                if (!string.IsNullOrWhiteSpace(azureRegion))
                {
                    request.Headers.Add("Ocp-Apim-Subscription-Region", azureRegion);
                }

                using var response = sharedHttpClient.SendAsync(request).GetAwaiter().GetResult();
                data = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
                if (!response.IsSuccessStatusCode)
                {
                    return ($"翻译接口返回错误 ({(int)response.StatusCode}): {data}", false);
                }
            }

            var dataObj = JsonSerializer.Deserialize<List<TranslationsResponse>>(data);
            string translated = dataObj?
                .FirstOrDefault()?
                .translations?
                .FirstOrDefault(x => string.Equals(x.to, toLang, StringComparison.OrdinalIgnoreCase))?
                .text
                ?? dataObj?.FirstOrDefault()?.translations?.FirstOrDefault()?.text
                ?? string.Empty;
            return (translated, true);
        }

        private async Task FetchOpenAIResponseAsync(string inputText, int seq)
        {
            if (openAIAPI == null) return;
            try
            {
                var chat = openAIAPI.Chat.CreateConversation();
                chat.AppendUserInput(inputText);
                string response = await chat.GetResponseFromChatbotAsync();
                if (!this.IsDisposed && seq == translateRequestSeq)
                {
                    richTextBox3.Text = response;
                }
            }
            catch (Exception ex)
            {
                if (!this.IsDisposed && seq == translateRequestSeq)
                {
                    richTextBox3.Text = $"OpenAI 调用失败: {ex.Message}";
                }
            }
        }

        private void btnPasteCommit_Click(object? sender, EventArgs e)
        {
            try
            {
                IDataObject? iData = Clipboard.GetDataObject();
                if (iData != null && iData.GetDataPresent(DataFormats.Text))
                {
                    string? text = iData.GetData(DataFormats.Text) as string;
                    if (text != null)
                    {
                        richTextBox1.Text = text.Replace("\r\n", " ").Replace("\n", " ");
                        GetResultAsync();
                        return;
                    }
                }
                MessageBox.Show("目前剪贴板中数据不可转换为文本", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Clipboard read failed: {ex.Message}");
            }
        }
    }
}