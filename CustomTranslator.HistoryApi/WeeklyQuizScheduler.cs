namespace CustomTranslator.HistoryApi;

public sealed class WeeklyQuizJobRunner
{
    private readonly HistoryRepository _repo;
    private readonly EmailService _email;
    private readonly ILogger<WeeklyQuizJobRunner> _logger;
    private readonly string _quizDir;
    private readonly int _defaultDays;
    private readonly int _defaultMaxWords;

    public WeeklyQuizJobRunner(
        HistoryRepository repo,
        EmailService email,
        ILogger<WeeklyQuizJobRunner> logger)
    {
        _repo = repo;
        _email = email;
        _logger = logger;
        _quizDir = Environment.GetEnvironmentVariable("QUIZ_DIR") ?? "/app/data/quizzes";
        _defaultDays = int.TryParse(Environment.GetEnvironmentVariable("QUIZ_DAYS"), out var d) ? d : 7;
        _defaultMaxWords = int.TryParse(Environment.GetEnvironmentVariable("QUIZ_MAX_WORDS"), out var m) ? m : 20;
    }

    public async Task<QuizJobResult> RunAsync(
        bool sendMail, int? days = null, int? maxWords = null, CancellationToken ct = default)
    {
        int useDays = days ?? _defaultDays;
        int useMax = maxWords ?? _defaultMaxWords;

        var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");
        var nowLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);

        var words = await _repo.FetchQuizWordsAsync(useDays, useMax, ct);
        string fileName = $"weekly-english-quiz-{nowLocal:yyyyMMdd-HHmmss}.pdf";
        string pdfPath = Path.Combine(_quizDir, fileName);

        QuizPdfGenerator.Generate(words, pdfPath, useDays);
        _logger.LogInformation("Generated quiz PDF: {Path} ({Count} words)", pdfPath, words.Count);

        if (!sendMail)
        {
            await _repo.LogQuizAsync(words.Count, pdfPath, null, "generated", "manual preview", ct);
            return new QuizJobResult(pdfPath, fileName, words.Count, false, "仅生成 PDF");
        }

        string subject = $"每周英语单词闯关试卷（{nowLocal:yyyy-MM-dd}，共 {words.Count} 词）";
        string body =
            $"你好！\n\n" +
            $"附件是本周的英语单词闯关试卷 PDF（最近 {useDays} 天翻译记录，共 {words.Count} 个词汇）。\n" +
            $"包含：第一关英译中、第二关中译英、第三关首尾提示拼写，以及最后一页参考答案。\n\n" +
            $"可以直接用 A4 纸打印练习！\n" +
            $"— CustomTranslator 自动推送";

        try
        {
            var (sent, msg) = await _email.SendQuizAsync(pdfPath, subject, body, null, ct);
            await _repo.LogQuizAsync(
                words.Count, pdfPath, sent ? _email.DefaultRecipient : null,
                sent ? "sent" : "saved_no_smtp", msg, ct);
            return new QuizJobResult(pdfPath, fileName, words.Count, sent, msg);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send quiz email");
            await _repo.LogQuizAsync(words.Count, pdfPath, _email.DefaultRecipient, "email_failed", ex.Message, ct);
            return new QuizJobResult(pdfPath, fileName, words.Count, false, $"发送失败: {ex.Message}");
        }
    }
}

public sealed class WeeklyQuizScheduler : BackgroundService
{
    private readonly WeeklyQuizJobRunner _runner;
    private readonly ILogger<WeeklyQuizScheduler> _logger;

    public WeeklyQuizScheduler(WeeklyQuizJobRunner runner, ILogger<WeeklyQuizScheduler> logger)
    {
        _runner = runner;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");

        while (!stoppingToken.IsCancellationRequested)
        {
            var nowUtc = DateTimeOffset.UtcNow;
            var nowLocal = TimeZoneInfo.ConvertTime(nowUtc, tz);
            var nextLocal = GetNextSaturdayAt8(nowLocal);
            var delay = nextLocal - nowLocal;
            if (delay < TimeSpan.Zero) delay = TimeSpan.FromMinutes(1);

            _logger.LogInformation("Next weekly quiz scheduled at {NextLocal} (Asia/Shanghai), in {Delay}", nextLocal, delay);

            try
            {
                await Task.Delay(delay, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await _runner.RunAsync(sendMail: true, ct: stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Scheduled weekly quiz run failed");
            }
        }
    }

    private static DateTimeOffset GetNextSaturdayAt8(DateTimeOffset nowLocal)
    {
        int daysUntilSat = ((int)DayOfWeek.Saturday - (int)nowLocal.DayOfWeek + 7) % 7;
        var candidate = new DateTimeOffset(
            nowLocal.Year, nowLocal.Month, nowLocal.Day, 8, 0, 0, nowLocal.Offset)
            .AddDays(daysUntilSat);

        if (candidate <= nowLocal)
        {
            candidate = candidate.AddDays(7);
        }
        return candidate;
    }
}
