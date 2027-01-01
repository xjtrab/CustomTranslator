namespace CustomTranslator.HistoryApi;

public sealed record HistoryItemIn(
    string? Id,
    string? FromLang,
    string? ToLang,
    string SourceText,
    string TranslatedText,
    long LatencyMs = 0,
    DateTimeOffset? Timestamp = null);

public sealed record BatchHistoryIn(List<HistoryItemIn> Items);

public sealed record HistoryRecord(
    string Id,
    string FromLang,
    string ToLang,
    string SourceText,
    string TranslatedText,
    long LatencyMs,
    int HitCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record QuizWord(
    string English,
    string Chinese,
    int HitCount,
    DateTimeOffset UpdatedAt,
    bool IsRecent);

public sealed record QuizJobResult(
    string PdfPath,
    string FileName,
    int WordCount,
    bool Sent,
    string Message);
