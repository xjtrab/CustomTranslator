using AzureCognitive;
using Microsoft.CognitiveServices.Speech;
using Microsoft.CognitiveServices.Speech.Audio;
using OpenAI_API;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CustomTranslator.Win
{
    public partial class Main : Form
    {
        private static readonly HttpClient sharedHttpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };

        private static bool ChinseToEnglish = false;
        private string azureEndpoint = "https://api.cognitive.microsofttranslator.com";
        private string azureSubscriptionKey = "6ce115202ae949d39a36fe506777b502";
        private string azureRegion = "eastasia";
        private string updateManifestUrl = UpdateService.DefaultPrimaryManifestUrl;
        private string customApiUrl = string.Empty;
        private string? OpenAIKey = Environment.GetEnvironmentVariable("OpenAIKey")
            ?? Environment.GetEnvironmentVariable("OPENAI_API_KEY");

        private KeyboardHook? k_hook;
        private string currentKey = string.Empty;
        private DateTime currentTime = DateTime.UtcNow;
        private OpenAIAPI? openAIAPI = null;
        private bool isUpdating = false;

        public Main()
        {
            LoadLocalSettings();
            InitializeComponent();
            this.Text = $"CustomTranslator v{UpdateService.GetCurrentVersionString()}";

            try
            {
                k_hook = new KeyboardHook();
                k_hook.KeyDownEvent += new KeyEventHandler(hook_KeyDown);//钩住键按下
                k_hook.Start();//安装键盘钩子
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"KeyboardHook init failed: {ex.Message}");
            }

            if (!string.IsNullOrWhiteSpace(OpenAIKey))
            {
                openAIAPI = new OpenAIAPI(OpenAIKey);
            }

            this.Shown += Main_Shown;
            this.FormClosing += Main_FormClosing;
        }

        private async void Main_Shown(object? sender, EventArgs e)
        {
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
                    btnPasteCommit_Click(this, EventArgs.Empty);
                    this.Activate();
                }
                currentKey = Keys.C.ToString() + Keys.Control.ToString();
                currentTime = DateTime.UtcNow;
            }
            else if (e.KeyValue == (int)Keys.Enter && this.ContainsFocus)
            {
                GetResultAsync();
            }
        }

        private void btnSwitch_Click(object sender, EventArgs e)
        {
            ChinseToEnglish = !ChinseToEnglish;
            lab1.Text = ChinseToEnglish ? "中文" : "English";
            lab2.Text = ChinseToEnglish ? "English" : "中文";
            if (!string.IsNullOrWhiteSpace(richTextBox1.Text))
            {
                GetResultAsync();
            }
        }

        private void btnSubmit_Click(object sender, EventArgs e)
        {
            GetResultAsync();
        }

        private void GetResultAsync()
        {
            BackgroundWorker work = new BackgroundWorker();
            work.DoWork += Work_DoWork;
            work.RunWorkerAsync();
        }

        private void Work_DoWork(object? sender, DoWorkEventArgs e)
        {
            GetResponseFromAzure();
            if (openAIAPI != null)
            {
                GetAIResponse();
            }
        }

        private string GetInputText()
        {
            string inputText = string.Empty;
            if (richTextBox1.InvokeRequired)
            {
                richTextBox1.Invoke(new MethodInvoker(delegate { inputText = richTextBox1.Text.Trim(); }));
            }
            else
            {
                inputText = richTextBox1.Text.Trim();
            }
            return inputText;
        }

        private static void SetRichText(RichTextBox box, string text)
        {
            if (box.IsDisposed) return;
            if (box.InvokeRequired)
            {
                box.Invoke(new MethodInvoker(delegate { box.Text = text; }));
            }
            else
            {
                box.Text = text;
            }
        }

        private void GetAIResponse()
        {
            if (openAIAPI == null) return;

            string inputText = GetInputText();
            if (string.IsNullOrWhiteSpace(inputText)) return;

            try
            {
                var chat = openAIAPI.Chat.CreateConversation();
                // now let's ask it a question'
                chat.AppendUserInput(inputText);
                // and get the response
                string response = chat.GetResponseFromChatbotAsync().GetAwaiter().GetResult();
                SetRichText(this.richTextBox3, response);
            }
            catch (Exception ex)
            {
                SetRichText(this.richTextBox3, $"OpenAI 调用失败: {ex.Message}");
            }
        }

        private void GetResponseFromAzure()
        {
            string inputText = GetInputText();
            if (string.IsNullOrWhiteSpace(inputText))
            {
                return;
            }

            string fromLang = ChinseToEnglish ? "zh-Hans" : "en";
            string toLang = ChinseToEnglish ? "en" : "zh-Hans";

            try
            {
                string data;
                if (!string.IsNullOrWhiteSpace(customApiUrl))
                {
                    var urlReal = new Uri(string.Format(
                        customApiUrl,
                        Uri.EscapeDataString(inputText),
                        ChinseToEnglish ? "zh-hans" : "en",
                        !ChinseToEnglish ? "zh-hans" : "en",
                        ChinseToEnglish));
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
                        SetRichText(richTextBox2, $"翻译接口返回错误 ({(int)response.StatusCode}): {data}");
                        return;
                    }
                }

                var dataObj = JsonSerializer.Deserialize<List<TranslationsResponse>>(data);
                var translated = dataObj?
                    .FirstOrDefault()?
                    .translations?
                    .FirstOrDefault(x => string.Equals(x.to, toLang, StringComparison.OrdinalIgnoreCase))?
                    .text
                    ?? dataObj?.FirstOrDefault()?.translations?.FirstOrDefault()?.text
                    ?? string.Empty;

                SetRichText(richTextBox2, translated);
            }
            catch (Exception ex)
            {
                SetRichText(richTextBox2, $"翻译请求失败: {ex.Message}");
            }
        }

        private void btnPasteCommit_Click(object? sender, EventArgs e)
        {
            IDataObject? iData = Clipboard.GetDataObject();
            if (iData != null && iData.GetDataPresent(DataFormats.Text))
            {
                //如果剪贴板中的数据是文本格式 
                string? text = iData.GetData(DataFormats.Text) as string;//检索与指定格式相关联的数据 
                if (text != null)
                {
                    text = text.Replace("\r\n", " ").Replace("\n", " ");
                    this.richTextBox1.Text = text;
                }
            }
            else
            {
                MessageBox.Show("目前剪贴板中数据不可转换为文本", "错误");
                return;
            }

            GetResultAsync();
        }

        private async void btnListen_Click(object sender, EventArgs e)
        {
            var config = SpeechConfig.FromSubscription("92255497bf4e497c835faa364e2719b8", "eastus");
            using var audioConfigStream = AudioInputStream.CreatePushStream();
            using var audioConfig = AudioConfig.FromStreamInput(audioConfigStream);
            using var speechRecognizer = new SpeechRecognizer(config, audioConfig);

            var stopRecognition = new TaskCompletionSource<int>();

            speechRecognizer.Recognizing += (s, e) =>
            {
                //richTextBox3.Text += $"RECOGNIZING: Text={e.Result.Text}";
                Debug.WriteLine($"RECOGNIZING: Text={e.Result.Text}");
            };

            speechRecognizer.Recognized += (s, e) =>
            {
                if (e.Result.Reason == ResultReason.RecognizedSpeech)
                {
                    //richTextBox3.Text += $"RECOGNIZED: Text={e.Result.Text}";
                    Debug.WriteLine($"RECOGNIZED: Text={e.Result.Text}");
                }
                else if (e.Result.Reason == ResultReason.NoMatch)
                {
                    Debug.WriteLine($"NOMATCH: Speech could not be recognized.");
                }
            };

            speechRecognizer.Canceled += (s, e) =>
            {
                Debug.WriteLine($"CANCELED: Reason={e.Reason}");

                if (e.Reason == CancellationReason.Error)
                {
                    Debug.WriteLine($"CANCELED: ErrorCode={e.ErrorCode}");
                    Debug.WriteLine($"CANCELED: ErrorDetails={e.ErrorDetails}");
                    Debug.WriteLine($"CANCELED: Did you set the speech resource key and region values?");
                }

                stopRecognition.TrySetResult(0);
            };

            speechRecognizer.SessionStopped += (s, e) =>
            {
                Console.WriteLine("\n    Session stopped event.");
                stopRecognition.TrySetResult(0);
            };

            await speechRecognizer.StartContinuousRecognitionAsync();
            this.btnListen.Enabled = false;
            // Waits for completion. Use Task.WaitAny to keep the task rooted.
            Task.WaitAny(new[] { stopRecognition.Task });
            this.btnListen.Enabled = true;
        }
    }
}