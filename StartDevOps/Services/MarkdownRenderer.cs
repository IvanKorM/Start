using System.Text;
using System.Text.RegularExpressions;

namespace StartDevOps.Services;

/// <summary>
/// Простой безопасный рендерер Markdown в HTML (в стиле Atlassian / CommonMark).
/// Поддерживает: заголовки (#, ##, ###), оглавление ([TOC]), жирный (**текст**),
/// курсив (*текст*), зачёркнутый (~~текст~~), встроенный код (`код`),
/// блоки кода и консоли (```bash / ```console — с кнопкой «Копировать»),
/// ссылки, изображения, списки (-, *, 1.), цитаты (>), горизонтальные линии (---).
/// Исходный HTML экранируется, разрешены только сгенерированные тегом разметки элементы.
/// </summary>
public static class MarkdownRenderer
{
    private static readonly Regex HeadingRx = new(@"^(#{1,6})\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex HrRx = new(@"^(-{3,}|\*{3,}|_{3,})$", RegexOptions.Compiled);
    private static readonly Regex UlRx = new(@"^\s*[-*+]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex OlRx = new(@"^\s*(\d+)[.)]\s+(.*)$", RegexOptions.Compiled);
    private static readonly Regex QuoteRx = new(@"^\s*>\s?(.*)$", RegexOptions.Compiled);
    private static readonly Regex FenceRx = new(@"^\s*```\s*([A-Za-z0-9_+-]*)\s*$", RegexOptions.Compiled);
    private static readonly Regex InlineCodeRx = new(@"`([^`\r\n]+)`", RegexOptions.Compiled);
    private static readonly Regex StrongRx = new(@"\*\*(.+?)\*\*", RegexOptions.Compiled);
    private static readonly Regex EmRx = new(@"(?<!\*)\*([^*\r\n]+)\*(?!\*)", RegexOptions.Compiled);
    private static readonly Regex StrikeRx = new(@"~~(.+?)~~", RegexOptions.Compiled);
    private static readonly Regex ImageRx = new(@"!\[([^\]]*)\]\(([^)\s]+)\)", RegexOptions.Compiled);
    private static readonly Regex LinkRx = new(@"(?<!!)\[([^\]]+)\]\(([^)\s]+)\)", RegexOptions.Compiled);
    private static readonly Regex SlugRx = new(@"[^\w\u0400-\u04FF-]+", RegexOptions.Compiled);
    private static readonly Regex VideoRx = new(@"@\{video\}\s*(\S+)", RegexOptions.Compiled);
    private static readonly Regex YoutubeIdRx = new(@"(?:youtube\.com/(?:watch\?v=|embed/|shorts/)|youtu\.be/)([\w-]{6,})", RegexOptions.IgnoreCase);

    /// <summary>Проверяет, содержит ли текст markdown-разметку.</summary>
    public static bool LooksLikeMarkdown(string text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (HeadingRx.IsMatch(line) || HrRx.IsMatch(line) || FenceRx.IsMatch(line)) return true;
            if (UlRx.IsMatch(line) || OlRx.IsMatch(line) || QuoteRx.IsMatch(line)) return true;
            if (line.Contains("```") || line.Contains("[TOC]", StringComparison.OrdinalIgnoreCase)) return true;
            if (VideoRx.IsMatch(line)) return true;
            if (ImageRx.IsMatch(line) || LinkRx.IsMatch(line)) return true;
            if (line.Contains("**") && line.IndexOf("**", StringComparison.Ordinal) + 2 < line.LastIndexOf("**", StringComparison.Ordinal)) return true;
        }
        return false;
    }

    /// <summary>Рендерит markdown в безопасный HTML.</summary>
    public static string Render(string markdown)
    {
        var toc = new List<(int level, string text, string slug)>();
        var blocks = new List<string>();
        var usedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var lines = (markdown ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        int i = 0;
        while (i < lines.Length)
        {
            var line = lines[i];

            // Блок кода / консоли: ```lang ... ```
            var fence = FenceRx.Match(line);
            if (fence.Success)
            {
                var lang = fence.Groups[1].Value.ToLowerInvariant();
                var codeLines = new List<string>();
                i++;
                while (i < lines.Length && !Regex.IsMatch(lines[i], @"^\s*```\s*$"))
                {
                    codeLines.Add(lines[i]);
                    i++;
                }
                if (i < lines.Length) i++; // закрывающий ```
                blocks.Add(RenderCodeBlock(lang, codeLines));
                continue;
            }

            // Оглавление
            if (line.Trim().Equals("[TOC]", StringComparison.OrdinalIgnoreCase))
            {
                blocks.Add("@@TOC@@");
                i++;
                continue;
            }

            // Горизонтальная линия
            if (HrRx.IsMatch(line.Trim()))
            {
                blocks.Add("<hr />");
                i++;
                continue;
            }

            // Заголовок
            var h = HeadingRx.Match(line);
            if (h.Success)
            {
                int level = h.Groups[1].Value.Length;
                var inner = h.Groups[2].Value.Trim();
                var html = RenderInline(inner);
                var plain = StripTags(html);
                var slug = MakeSlug(plain, usedSlugs);
                toc.Add((level, plain, slug));
                blocks.Add($"<h{level} id=\"{slug}\">{html}</h{level}>");
                i++;
                continue;
            }

            // Цитата
            if (QuoteRx.IsMatch(line))
            {
                var quoteLines = new List<string>();
                while (i < lines.Length && QuoteRx.IsMatch(lines[i]))
                {
                    quoteLines.Add(RenderInline(QuoteRx.Match(lines[i]).Groups[1].Value.Trim()));
                    i++;
                }
                blocks.Add($"<blockquote>{string.Join("<br />", quoteLines)}</blockquote>");
                continue;
            }

            // Маркированный список
            if (UlRx.IsMatch(line))
            {
                var items = new List<string>();
                while (i < lines.Length && UlRx.IsMatch(lines[i]))
                {
                    items.Add($"<li>{RenderInline(UlRx.Match(lines[i]).Groups[1].Value.Trim())}</li>");
                    i++;
                }
                blocks.Add($"<ul>{string.Join("", items)}</ul>");
                continue;
            }

            // Нумерованный список
            if (OlRx.IsMatch(line))
            {
                var items = new List<string>();
                while (i < lines.Length && OlRx.IsMatch(lines[i]))
                {
                    items.Add($"<li>{RenderInline(OlRx.Match(lines[i]).Groups[2].Value.Trim())}</li>");
                    i++;
                }
                blocks.Add($"<ol>{string.Join("", items)}</ol>");
                continue;
            }

            // Пустая строка
            if (string.IsNullOrWhiteSpace(line))
            {
                i++;
                continue;
            }

            // Абзац (строки до пустой строки или следующего блока)
            var para = new List<string> { line };
            i++;
            while (i < lines.Length &&
                   !string.IsNullOrWhiteSpace(lines[i]) &&
                   !HeadingRx.IsMatch(lines[i]) &&
                   !FenceRx.IsMatch(lines[i]) &&
                   !UlRx.IsMatch(lines[i]) &&
                   !OlRx.IsMatch(lines[i]) &&
                   !QuoteRx.IsMatch(lines[i]) &&
                   !HrRx.IsMatch(lines[i].Trim()) &&
                   !lines[i].Trim().Equals("[TOC]", StringComparison.OrdinalIgnoreCase))
            {
                para.Add(lines[i]);
                i++;
            }
            blocks.Add($"<p>{string.Join("<br />", para.Select(RenderInline))}</p>");
        }

        var sb = new StringBuilder();
        foreach (var block in blocks)
        {
            if (block == "@@TOC@@")
            {
                sb.Append(RenderToc(toc));
            }
            else
            {
                sb.Append(block);
            }
        }
        return sb.ToString();
    }

    /// <summary>Рендерит контент урока: markdown → HTML, обычный текст → абзацы.</summary>
    public static string RenderLessonContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return "";
        if (LooksLikeMarkdown(content)) return Render(content);

        // Обратная совместимость: обычный текст без разметки
        var paragraphs = content
            .Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .Select(Escape);
        return string.Join("", paragraphs.Select(p => $"<p>{p}</p>"));
    }

    private static string RenderToc(List<(int level, string text, string slug)> toc)
    {
        if (toc.Count == 0) return "";
        var minLevel = toc.Min(t => t.level);
        var sb = new StringBuilder();
        sb.Append("<nav class=\"md-toc\"><div class=\"md-toc-title\"><i class=\"fas fa-list\"></i> Оглавление</div><ul>");
        foreach (var (level, text, slug) in toc)
        {
            var cls = $"toc-{Math.Max(1, Math.Min(3, level - minLevel + 1))}";
            sb.Append($"<li class=\"{cls}\"><a href=\"#{slug}\">{Escape(text)}</a></li>");
        }
        sb.Append("</ul></nav>");
        return sb.ToString();
    }

    private static string RenderCodeBlock(string lang, List<string> codeLines)
    {
        var code = Escape(string.Join("\n", codeLines));
        var isConsole = lang is "bash" or "sh" or "shell" or "console" or "terminal" or "cmd" or "powershell" or "ps1";
        var cssLang = lang switch
        {
            "bash" or "sh" or "shell" => "language-bash",
            "console" or "terminal" or "cmd" => "language-console",
            "powershell" or "ps1" => "language-powershell",
            _ => ""
        };
        var icon = isConsole ? "fa-terminal" : "fa-code";
        var label = string.IsNullOrEmpty(lang) ? "Код" : lang.ToUpperInvariant();

        var sb = new StringBuilder();
        sb.Append($"<div class=\"md-code-block {(isConsole ? "md-console" : "")}\">");
        sb.Append($"<div class=\"md-code-header\"><span class=\"md-code-lang\"><i class=\"fas {icon}\"></i> {Escape(label)}</span>");
        sb.Append("<button type=\"button\" class=\"md-copy-btn\" data-copy-target=\"{ID}\" title=\"Скопировать в буфер обмена\">" +
                  "<i class=\"fas fa-copy\"></i> Копировать</button>");
        sb.Append("</div>");
        sb.Append($"<pre><code class=\"{cssLang}\">{code}</code></pre>");
        sb.Append("</div>");

        // Генерируем уникальный id для кнопки копирования
        var id = "code-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        return sb.ToString().Replace("{ID}", id);
    }

    private static string RenderInline(string text)
    {
        var s = Escape(text);

        // Видео: @{video}URL (YouTube, прямой URL или data:video/...)
        s = VideoRx.Replace(s, m => RenderVideo(m.Groups[1].Value));

        // Изображения: ![alt](url)
        s = ImageRx.Replace(s, m =>
        {
            var alt = m.Groups[1].Value;
            var url = SanitizeUrl(m.Groups[2].Value);
            return url == null ? m.Value : $"<img src=\"{attrEsc(url)}\" alt=\"{attrEsc(StripTags(alt))}\" class=\"md-image\" loading=\"lazy\" />";
        });

        // Ссылки: [текст](url)
        s = LinkRx.Replace(s, m =>
        {
            var inner = m.Groups[1].Value;
            var url = SanitizeUrl(m.Groups[2].Value);
            return url == null ? m.Value : $"<a href=\"{attrEsc(url)}\" target=\"_blank\" rel=\"noopener noreferrer\">{inner}</a>";
        });

        s = InlineCodeRx.Replace(s, "<code>$1</code>");
        s = StrongRx.Replace(s, "<strong>$1</strong>");
        s = StrikeRx.Replace(s, "<del>$1</del>");
        s = EmRx.Replace(s, "<em>$1</em>");
        return s;
    }

    private static string RenderVideo(string url)
    {
        url = url.Trim();

        // YouTube → iframe-встраивание
        var yt = YoutubeIdRx.Match(url);
        if (yt.Success)
        {
            var vid = Escape(yt.Groups[1].Value);
            return $"<div class=\"md-video-wrapper\"><iframe class=\"md-video\" src=\"https://www.youtube-nocookie.com/embed/{vid}\" " +
                   "title=\"Видео\" frameborder=\"0\" allow=\"accelerometer; autoplay; clipboard-write; encrypted-media; gyroscope; picture-in-picture\" allowfullscreen></iframe></div>";
        }

        // Встроенный плеер Vimeo
        var vimeo = Regex.Match(url, @"vimeo\.com/(?:video/)?(\d+)", RegexOptions.IgnoreCase);
        if (vimeo.Success)
        {
            var vid = Escape(vimeo.Groups[1].Value);
            return $"<div class=\"md-video-wrapper\"><iframe class=\"md-video\" src=\"https://player.vimeo.com/video/{vid}\" " +
                   "title=\"Видео\" frameborder=\"0\" allow=\"autoplay; fullscreen; picture-in-picture\" allowfullscreen></iframe></div>";
        }

        // Прямой URL или data: URI видео/картинки → <video> / <img>
        if (url.StartsWith("data:video/", StringComparison.OrdinalIgnoreCase))
        {
            return $"<video class=\"md-video\" controls preload=\"metadata\" src=\"{attrEsc(url)}\"></video>";
        }
        if (url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
        {
            return $"<img class=\"md-image\" loading=\"lazy\" src=\"{attrEsc(url)}\" alt=\"\" />";
        }
        var safe = SanitizeUrl(url);
        if (safe != null)
        {
            return $"<video class=\"md-video\" controls preload=\"metadata\" src=\"{attrEsc(safe)}\"></video>";
        }
        return Escape("@{video}" + url);
    }

    private static string? SanitizeUrl(string url)
    {
        url = url.Trim();
        if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase) ||
            url.StartsWith("/"))
        {
            return url;
        }
        return null;
    }

    private static string Escape(string text)
    {
        return System.Net.WebUtility.HtmlEncode(text ?? "");
    }

    private static string attrEsc(string text)
    {
        return Escape(text).Replace("'", "&#39;");
    }

    private static string StripTags(string html)
    {
        return Regex.Replace(html, "<[^>]*>", "");
    }

    private static string MakeSlug(string text, HashSet<string> used)
    {
        var slug = SlugRx.Replace(text.Trim().ToLowerInvariant(), "-").Trim('-');
        if (string.IsNullOrEmpty(slug)) slug = "section";
        var baseSlug = slug;
        int n = 2;
        while (!used.Add(slug))
        {
            slug = $"{baseSlug}-{n++}";
        }
        return slug;
    }
}
