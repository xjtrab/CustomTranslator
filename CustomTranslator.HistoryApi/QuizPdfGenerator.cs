using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CustomTranslator.HistoryApi;

public static class QuizPdfGenerator
{
    private static readonly object FontLock = new();
    private static bool _initialized;
    private static string _fontFamily = "Noto Sans CJK SC";

    private static void EnsureInitialized()
    {
        if (_initialized) return;
        lock (FontLock)
        {
            if (_initialized) return;
            QuestPDF.Settings.License = LicenseType.Community;

            string[] fontCandidates =
            [
                "/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/truetype/noto/NotoSansCJK-Regular.ttc",
                "/usr/share/fonts/opentype/noto/NotoSerifCJK-Regular.ttc",
                "/usr/share/fonts/truetype/wqy/wqy-zenhei.ttc",
            ];

            foreach (var path in fontCandidates)
            {
                if (File.Exists(path))
                {
                    try
                    {
                        using var stream = File.OpenRead(path);
                        FontManager.RegisterFont(stream);
                        break;
                    }
                    catch
                    {
                        // Ignore and try next candidate
                    }
                }
            }

            _initialized = true;
        }
    }

    public static string Generate(List<QuizWord> words, string outputPath, int days = 7)
    {
        EnsureInitialized();
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath) ?? ".");

        var tz = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");
        var nowLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, tz);
        string dateLabel = nowLocal.ToString("yyyy-MM-dd");

        var rng = new Random(nowLocal.Year * 10000 + nowLocal.Month * 100 + nowLocal.Day);
        var pool = words.OrderBy(_ => rng.Next()).ToList();

        List<QuizWord> stage1, stage2, stage3;
        if (pool.Count == 0)
        {
            stage1 = stage2 = stage3 = [];
        }
        else if (pool.Count <= 6)
        {
            stage1 = stage2 = stage3 = pool;
        }
        else
        {
            int s1End = Math.Max(1, pool.Count / 3);
            int s2End = Math.Max(s1End + 1, (pool.Count * 2) / 3);
            stage1 = pool.Take(s1End).ToList();
            stage2 = pool.Skip(s1End).Take(s2End - s1End).ToList();
            stage3 = pool.Skip(s2End).ToList();
        }

        Document.Create(container =>
        {
            // Quiz Pages
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(15, Unit.Millimetre);
                page.DefaultTextStyle(x => x.FontFamily(_fontFamily).FontSize(10).FontColor("#1E293B"));

                page.Content().Column(col =>
                {
                    col.Spacing(8);

                    col.Item().AlignCenter().Text("每周英语单词闯关试卷")
                        .FontSize(19).Bold().FontColor("#0F172A");

                    col.Item().AlignCenter()
                        .Text($"生成日期：{dateLabel}  ·  来源：最近 {days} 天翻译记录  ·  共 {pool.Count} 个词汇  ·  满分：100 分")
                        .FontSize(9.5f).FontColor("#475569");

                    col.Item().Background("#F1F5F9").Border(0.6f).BorderColor("#CBD5E1").Padding(8)
                        .Row(row =>
                        {
                            row.RelativeItem().AlignCenter().Text("姓名：____________").FontColor("#334155");
                            row.RelativeItem().AlignCenter().Text("用时：______ 分钟").FontColor("#334155");
                            row.RelativeItem().AlignCenter().Text("得分：______ / 100").FontColor("#334155");
                        });

                    if (pool.Count == 0)
                    {
                        col.Item().PaddingTop(24).Text(
                            "当前数据库中还没有足够的英语单词翻译记录。请在 CustomTranslator 客户端多查几个单词，下周六早 8 点会自动生成完整闯关试卷！")
                            .FontSize(11).FontColor("#334155");
                    }
                    else
                    {
                        AddStage1(col, stage1);
                        AddStage2(col, stage2);
                        AddStage3(col, stage3);
                    }
                });

                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("CustomTranslator 每周英语闯关卷  ·  第 ").FontSize(8.5f).FontColor("#94A3B8");
                    x.CurrentPageNumber().FontSize(8.5f).FontColor("#94A3B8");
                    x.Span(" 页").FontSize(8.5f).FontColor("#94A3B8");
                });
            });

            // Answer Key Page
            if (pool.Count > 0)
            {
                container.Page(page =>
                {
                    page.Size(PageSizes.A4);
                    page.Margin(15, Unit.Millimetre);
                    page.DefaultTextStyle(x => x.FontFamily(_fontFamily).FontSize(10).FontColor("#1E293B"));

                    page.Content().Column(col =>
                    {
                        col.Spacing(8);
                        col.Item().AlignCenter().Text($"参考答案（{dateLabel}）")
                            .FontSize(18).Bold().FontColor("#0F172A");

                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(columns =>
                            {
                                columns.ConstantColumn(56);
                                columns.ConstantColumn(40);
                                columns.RelativeColumn(1.2f);
                                columns.RelativeColumn(1.5f);
                                columns.ConstantColumn(54);
                            });

                            table.Header(h =>
                            {
                                foreach (var title in new[] { "关卡", "题号", "英文", "中文释义", "查询次数" })
                                {
                                    h.Cell().Background("#0F172A").Border(0.5f).BorderColor("#CBD5E1")
                                        .Padding(6).AlignCenter()
                                        .Text(title).Bold().FontColor(Colors.White).FontSize(9.5f);
                                }
                            });

                            int rowIdx = 0;
                            foreach (var (label, group) in new[]
                                     {
                                         ("第一关", stage1),
                                         ("第二关", stage2),
                                         ("第三关", stage3)
                                     })
                            {
                                for (int i = 0; i < group.Count; i++)
                                {
                                    var w = group[i];
                                    string bg = rowIdx++ % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                                    AddCell(table, label, bg, true);
                                    AddCell(table, (i + 1).ToString(), bg, true);
                                    AddCell(table, w.English, bg, false);
                                    AddCell(table, w.Chinese, bg, false);
                                    AddCell(table, w.HitCount.ToString(), bg, true);
                                }
                            }
                        });
                    });
                });
            }
        }).GeneratePdf(outputPath);

        return outputPath;
    }

    private static void AddStage1(ColumnDescriptor col, List<QuizWord> items)
    {
        col.Item().PaddingTop(6).Text($"第一关：英译中热身关（共 {items.Count} 题）")
            .FontSize(12.5f).Bold().FontColor("#1D4ED8");
        col.Item().Text("请根据英文单词或短语，在右侧写出中文意思。").FontSize(9).FontColor("#64748B");
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(40);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(1.6f);
            });
            HeaderRow(table, ["题号", "英文单词 / 短语", "你的中文释义"]);
            for (int i = 0; i < items.Count; i++)
            {
                string bg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                AddCell(table, (i + 1).ToString(), bg, true);
                AddCell(table, items[i].English, bg, false);
                AddCell(table, "", bg, false);
            }
        });
    }

    private static void AddStage2(ColumnDescriptor col, List<QuizWord> items)
    {
        col.Item().PaddingTop(8).Text($"第二关：中译英默写关（共 {items.Count} 题）")
            .FontSize(12.5f).Bold().FontColor("#1D4ED8");
        col.Item().Text("请根据中文意思，默写出对应的英文单词或短语。").FontSize(9).FontColor("#64748B");
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(40);
                c.RelativeColumn(1.3f);
                c.RelativeColumn(1.4f);
            });
            HeaderRow(table, ["题号", "中文释义", "你的英文拼写"]);
            for (int i = 0; i < items.Count; i++)
            {
                string bg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                AddCell(table, (i + 1).ToString(), bg, true);
                AddCell(table, items[i].Chinese, bg, false);
                AddCell(table, "", bg, false);
            }
        });
    }

    private static void AddStage3(ColumnDescriptor col, List<QuizWord> items)
    {
        col.Item().PaddingTop(8).Text($"第三关：首尾提示终极关（共 {items.Count} 题）")
            .FontSize(12.5f).Bold().FontColor("#1D4ED8");
        col.Item().Text("根据首尾字母提示与中文释义，补全完整英文单词。").FontSize(9).FontColor("#64748B");
        col.Item().Table(table =>
        {
            table.ColumnsDefinition(c =>
            {
                c.ConstantColumn(36);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(1.1f);
                c.RelativeColumn(1.0f);
            });
            HeaderRow(table, ["题号", "中文释义", "拼写提示", "完整答案"]);
            for (int i = 0; i < items.Count; i++)
            {
                string bg = i % 2 == 0 ? "#FFFFFF" : "#F8FAFC";
                AddCell(table, (i + 1).ToString(), bg, true);
                AddCell(table, items[i].Chinese, bg, false);
                AddCell(table, MaskWord(items[i].English), bg, false);
                AddCell(table, "", bg, false);
            }
        });
    }

    private static void HeaderRow(TableDescriptor table, string[] headers)
    {
        table.Header(h =>
        {
            foreach (var title in headers)
            {
                h.Cell().Background("#EFF6FF").Border(0.5f).BorderColor("#CBD5E1")
                    .Padding(6).AlignCenter()
                    .Text(title).Bold().FontColor("#1E3A8A").FontSize(9.5f);
            }
        });
    }

    private static void AddCell(TableDescriptor table, string text, string bg, bool center)
    {
        var cell = table.Cell().Background(bg).Border(0.5f).BorderColor("#CBD5E1")
            .PaddingVertical(7).PaddingHorizontal(6);
        if (center) cell.AlignCenter().Text(text);
        else cell.AlignLeft().Text(text);
    }

    private static string MaskWord(string word)
    {
        if (word.Length <= 2) return string.Join(" ", Enumerable.Repeat("_", word.Length));
        var parts = new List<string>(word.Length);
        for (int i = 0; i < word.Length; i++)
        {
            char c = word[i];
            if (c == ' ') parts.Add("  ");
            else if (c is '-' or '\'') parts.Add(c.ToString());
            else if (i == 0 || i == word.Length - 1) parts.Add(c.ToString());
            else parts.Add("_");
        }
        return string.Join(" ", parts);
    }
}
