using System.Text.Json;

namespace CustomTranslator.Win
{
    public sealed class TranslationHistoryItem
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;
        public string FromLang { get; set; } = "en";
        public string ToLang { get; set; } = "zh-Hans";
        public string SourceText { get; set; } = string.Empty;
        public string TranslatedText { get; set; } = string.Empty;
        public long LatencyMs { get; set; }
    }

    public sealed class TranslationHistoryService
    {
        public const int DefaultMaxItems = 200;

        private readonly string _filePath;
        private readonly int _maxItems;
        private readonly object _syncLock = new();
        private readonly List<TranslationHistoryItem> _items = new();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public TranslationHistoryService(string? filePath = null, int maxItems = DefaultMaxItems)
        {
            _filePath = string.IsNullOrWhiteSpace(filePath)
                ? GetDefaultFilePath()
                : filePath;
            _maxItems = Math.Max(1, maxItems);
            LoadUnsafe();
        }

        public string FilePath => _filePath;

        public static string GetDefaultFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "CustomTranslator", "history.json");
        }

        public IReadOnlyList<TranslationHistoryItem> GetAll()
        {
            lock (_syncLock)
            {
                return _items.ToList();
            }
        }

        public IReadOnlyList<TranslationHistoryItem> Search(string? query)
        {
            lock (_syncLock)
            {
                if (string.IsNullOrWhiteSpace(query))
                {
                    return _items.ToList();
                }

                string keyword = query.Trim();
                return _items
                    .Where(item =>
                        item.SourceText.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
                        item.TranslatedText.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }
        }

        public TranslationHistoryItem AddOrUpdate(
            string fromLang,
            string toLang,
            string sourceText,
            string translatedText,
            long latencyMs)
        {
            string normalizedSource = sourceText.Trim();
            string normalizedTarget = translatedText.Trim();

            lock (_syncLock)
            {
                _items.RemoveAll(item =>
                    string.Equals(item.FromLang, fromLang, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.ToLang, toLang, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(item.SourceText, normalizedSource, StringComparison.Ordinal));

                var entry = new TranslationHistoryItem
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Timestamp = DateTimeOffset.UtcNow,
                    FromLang = fromLang,
                    ToLang = toLang,
                    SourceText = normalizedSource,
                    TranslatedText = normalizedTarget,
                    LatencyMs = Math.Max(0, latencyMs)
                };

                _items.Insert(0, entry);

                if (_items.Count > _maxItems)
                {
                    _items.RemoveRange(_maxItems, _items.Count - _maxItems);
                }

                SaveUnsafe();
                return entry;
            }
        }

        public bool Delete(string id)
        {
            if (string.IsNullOrWhiteSpace(id))
            {
                return false;
            }

            lock (_syncLock)
            {
                int removed = _items.RemoveAll(item => string.Equals(item.Id, id, StringComparison.Ordinal));
                if (removed > 0)
                {
                    SaveUnsafe();
                    return true;
                }
                return false;
            }
        }

        public void Clear()
        {
            lock (_syncLock)
            {
                if (_items.Count == 0 && !File.Exists(_filePath))
                {
                    return;
                }
                _items.Clear();
                SaveUnsafe();
            }
        }

        private void LoadUnsafe()
        {
            _items.Clear();
            try
            {
                if (!File.Exists(_filePath))
                {
                    return;
                }

                string json = File.ReadAllText(_filePath);
                if (string.IsNullOrWhiteSpace(json))
                {
                    return;
                }

                var loaded = JsonSerializer.Deserialize<List<TranslationHistoryItem>>(json);
                if (loaded != null)
                {
                    _items.AddRange(loaded
                        .Where(x => !string.IsNullOrWhiteSpace(x.SourceText) || !string.IsNullOrWhiteSpace(x.TranslatedText))
                        .OrderByDescending(x => x.Timestamp)
                        .Take(_maxItems));
                }
            }
            catch
            {
                // Ignore corrupted history file and start fresh
                _items.Clear();
            }
        }

        private void SaveUnsafe()
        {
            try
            {
                string? dir = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrWhiteSpace(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string tempPath = _filePath + ".tmp";
                string json = JsonSerializer.Serialize(_items, JsonOptions);
                File.WriteAllText(tempPath, json);
                File.Move(tempPath, _filePath, overwrite: true);
            }
            catch
            {
                // Ignore disk write errors to avoid interrupting translation flow
            }
        }
    }
}
