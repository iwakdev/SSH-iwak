using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace iwakssh.Services;

/// <summary>
/// Parses ANSI/VT100 terminal streams into colored WPF FlowDocument runs and provides demo Ubuntu neofetch output.
/// </summary>
public sealed class AnsiTerminalParser
{
    private static readonly Brush DefaultForeground = CreateFrozenBrush("#DCE4F7");
    private static readonly Brush DimForeground = CreateFrozenBrush("#94A3B8");
    private static readonly Brush PromptGreen = CreateFrozenBrush("#4ADE80");
    private static readonly Brush PromptBlue = CreateFrozenBrush("#60A5FA");
    private static readonly Brush UbuntuOrange = CreateFrozenBrush("#F97316");
    private static readonly Brush UbuntuRed = CreateFrozenBrush("#EF4444");

    private static readonly Brush[] Ansi16Palette =
    [
        CreateFrozenBrush("#1E293B"), // 0 Black
        CreateFrozenBrush("#EF4444"), // 1 Red
        CreateFrozenBrush("#22C55E"), // 2 Green
        CreateFrozenBrush("#F59E0B"), // 3 Yellow
        CreateFrozenBrush("#3B82F6"), // 4 Blue
        CreateFrozenBrush("#A855F7"), // 5 Magenta
        CreateFrozenBrush("#06B6D4"), // 6 Cyan
        CreateFrozenBrush("#CBD5E1"), // 7 White
        CreateFrozenBrush("#475569"), // 8 Bright Black
        CreateFrozenBrush("#F87171"), // 9 Bright Red
        CreateFrozenBrush("#4ADE80"), // 10 Bright Green
        CreateFrozenBrush("#FACC15"), // 11 Bright Yellow
        CreateFrozenBrush("#60A5FA"), // 12 Bright Blue
        CreateFrozenBrush("#C084FC"), // 13 Bright Magenta
        CreateFrozenBrush("#22D3EE"), // 14 Bright Cyan
        CreateFrozenBrush("#F8FAFC"), // 15 Bright White
    ];

    private static readonly Regex OscSequenceRegex = new(@"\x1B\][^\x07\x1B]*(?:\x07|\x1B\\)", RegexOptions.Compiled);
    private static readonly Regex CsiSequenceRegex = new(@"\x1B\[([0-9;?]*?)([@-~])", RegexOptions.Compiled);

    private Brush _currentForeground = DefaultForeground;
    private bool _isBold;

    public void ResetFormatting()
    {
        _currentForeground = DefaultForeground;
        _isBold = false;
    }

    public static FlowDocument CreateTerminalDocument()
    {
        var doc = new FlowDocument
        {
            PagePadding = new Thickness(16, 14, 16, 14),
            Background = Brushes.Transparent,
            Foreground = DefaultForeground,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Courier New"),
            FontSize = 13,
            LineHeight = 19,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight
        };
        doc.Blocks.Add(new Paragraph { Margin = new Thickness(0) });
        return doc;
    }

    public void AppendAnsiText(FlowDocument document, string rawText)
    {
        if (string.IsNullOrEmpty(rawText))
            return;

        // Strip OSC sequences (e.g. window title updates) and normalize line endings.
        string cleaned = OscSequenceRegex.Replace(rawText, string.Empty)
            .Replace("\r\n", "\n");

        var paragraph = EnsureParagraph(document);
        int cursor = 0;

        foreach (Match match in CsiSequenceRegex.Matches(cleaned))
        {
            if (match.Index > cursor)
            {
                AppendPlainSegment(document, ref paragraph, cleaned.Substring(cursor, match.Index - cursor));
            }

            string parameters = match.Groups[1].Value;
            char command = match.Groups[2].Value[0];
            HandleCsiCommand(document, ref paragraph, parameters, command);

            cursor = match.Index + match.Length;
        }

        if (cursor < cleaned.Length)
        {
            AppendPlainSegment(document, ref paragraph, cleaned.Substring(cursor));
        }

        TrimExcessLines(document, maxParagraphs: 1200);
    }

    public static void AppendSystemLine(FlowDocument document, string text, string hexColor = "#94A3B8")
    {
        var paragraph = EnsureParagraph(document);
        if (paragraph.Inlines.Count > 0)
        {
            paragraph = new Paragraph { Margin = new Thickness(0) };
            document.Blocks.Add(paragraph);
        }

        paragraph.Inlines.Add(new Run(text)
        {
            Foreground = CreateFrozenBrush(hexColor)
        });

        var next = new Paragraph { Margin = new Thickness(0) };
        document.Blocks.Add(next);
    }

    public static void RenderDemoScreen(FlowDocument document, string username, string hostName)
    {
        document.Blocks.Clear();
        string promptUser = string.IsNullOrWhiteSpace(username) ? "root" : username;

        AddLine(document, ("Welcome to Ubuntu 24.04 LTS (GNU/Linux 6.8.0-45-generic x86_64)", DefaultForeground, false));
        AddLine(document, ("", DefaultForeground, false));
        AddLine(document, ("  * Documentation:  https://help.ubuntu.com", DimForeground, false));
        AddLine(document, ("  * Management:     https://landscape.canonical.com", DimForeground, false));
        AddLine(document, ("  * Support:        https://ubuntu.com/support", DimForeground, false));
        AddLine(document, ("", DefaultForeground, false));
        AddLine(document, ($"Last login: {DateTime.Now.AddMinutes(-12):ddd MMM dd HH:mm:ss yyyy} from 192.168.1.5", DimForeground, false));
        AddLine(document,
            ($"{promptUser}@ubuntu", PromptGreen, true),
            (":", DefaultForeground, false),
            ("~#", PromptBlue, true),
            (" neofetch", DefaultForeground, false));
        AddLine(document, ("", DefaultForeground, false));

        (string Art, string Label, string Value)[] neofetchRows =
        [
            ("            .-/+oossssoo+/-.               ", $"{promptUser}@ubuntu", ""),
            ("        `:+ssssssssssssssssss+:`           ", "-----------", ""),
            ("      -+ssssssssssssssssssyyssss+-         ", "OS: ", "Ubuntu 24.04 LTS x86_64"),
            ("    .ossssssssssssssssssdMMMNysssso.       ", "Host: ", hostName),
            ("   /ssssssssssshdmmNNmmyNMMMMhssssss/      ", "Kernel: ", "6.8.0-45-generic"),
            ("  +ssssssssshmydMMMMMMMNddddyssssssss+     ", "Uptime: ", "12 mins"),
            (" /sssssssshNMMMyhhyyyyhmNMMMNhssssssss/    ", "Packages: ", "1987 (dpkg)"),
            (".ssssssssdMMMNhsssssssssshNMMMdssssssss.   ", "Shell: ", "bash 5.2.21"),
            ("+sssshhhyNMMNyssssssssssssyNMMMysssssss+   ", "Resolution: ", "1920x1080"),
            ("ossyNMMMNyMMhsssssssssssssshmmmhssssssso   ", "DE: ", "GNOME 46.0"),
            ("ossyNMMMNyMMhsssssssssssssshmmmhssssssso   ", "WM: ", "Mutter"),
            ("+sssshhhyNMMNyssssssssssssyNMMMysssssss+   ", "Theme: ", "Yaru-dark"),
            (".ssssssssdMMMNhsssssssssshNMMMdssssssss.   ", "Icons: ", "Yaru"),
            (" /sssssssshNMMMyhhyyyyhdNMMMNhssssssss/    ", "Terminal: ", "xterm-256color"),
            ("  +sssssssssdmydMMMMMMMMddddyssssssss+     ", "", ""),
            ("   /ssssssssssshdmNNNNmyNMMMMhssssss/      ", "", ""),
            ("    .ossssssssssssssssssdMMMNysssso.       ", "", ""),
            ("      -+sssssssssssssssssyyyssss+-         ", "", ""),
            ("        `:+ssssssssssssssssss+:`           ", "", ""),
            ("            .-/+oossssoo+/-.               ", "", ""),
        ];

        for (int i = 0; i < neofetchRows.Length; i++)
        {
            var row = neofetchRows[i];
            if (i == 0)
            {
                AddLine(document,
                    (row.Art, UbuntuOrange, true),
                    (row.Label, UbuntuRed, true));
            }
            else if (i == 1)
            {
                AddLine(document,
                    (row.Art, UbuntuOrange, true),
                    (row.Label, DimForeground, false));
            }
            else if (!string.IsNullOrEmpty(row.Label))
            {
                AddLine(document,
                    (row.Art, UbuntuRed, false),
                    (row.Label, UbuntuRed, true),
                    (row.Value, DefaultForeground, false));
            }
            else if (i == 15)
            {
                // Render ANSI palette blocks row just like neofetch.
                var p = new Paragraph { Margin = new Thickness(0) };
                p.Inlines.Add(new Run(row.Art) { Foreground = UbuntuOrange });
                string[] paletteHex = ["#334155", "#DC2626", "#EA580C", "#FACC15", "#60A5FA", "#A855F7", "#38BDF8", "#E2E8F0"];
                foreach (string hex in paletteHex)
                {
                    p.Inlines.Add(new Run("███") { Foreground = CreateFrozenBrush(hex) });
                }
                document.Blocks.Add(p);
            }
            else
            {
                AddLine(document, (row.Art, UbuntuOrange, false));
            }
        }

        AddLine(document, ("", DefaultForeground, false));
        AddLine(document,
            ($"{promptUser}@ubuntu", PromptGreen, true),
            (":", DefaultForeground, false),
            ("~#", PromptBlue, true),
            (" ", DefaultForeground, false));
    }

    private void HandleCsiCommand(FlowDocument document, ref Paragraph paragraph, string parameters, char command)
    {
        if (command == 'm')
        {
            ApplySgr(parameters);
            return;
        }

        // Clear screen: \x1b[2J or \x1b[3J
        if (command == 'J' && (parameters == "2" || parameters == "3"))
        {
            document.Blocks.Clear();
            paragraph = EnsureParagraph(document);
        }
    }

    private void ApplySgr(string parameters)
    {
        if (string.IsNullOrEmpty(parameters))
        {
            ResetFormatting();
            return;
        }

        string[] parts = parameters.Split(';');
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], out int code))
                continue;

            switch (code)
            {
                case 0:
                    ResetFormatting();
                    break;
                case 1:
                    _isBold = true;
                    break;
                case 22:
                    _isBold = false;
                    break;
                case 39:
                    _currentForeground = DefaultForeground;
                    break;
                case >= 30 and <= 37:
                    _currentForeground = Ansi16Palette[code - 30 + (_isBold ? 8 : 0)];
                    break;
                case >= 90 and <= 97:
                    _currentForeground = Ansi16Palette[code - 90 + 8];
                    break;
                case 38 when i + 2 < parts.Length && parts[i + 1] == "5":
                    if (int.TryParse(parts[i + 2], out int colorIndex))
                    {
                        _currentForeground = Resolve256Color(colorIndex);
                    }
                    i += 2;
                    break;
            }
        }
    }

    private void AppendPlainSegment(FlowDocument document, ref Paragraph paragraph, string text)
    {
        var buffer = new StringBuilder(text.Length);

        foreach (char ch in text)
        {
            switch (ch)
            {
                case '\n':
                    FlushBuffer(paragraph, buffer);
                    paragraph = new Paragraph { Margin = new Thickness(0) };
                    document.Blocks.Add(paragraph);
                    break;
                case '\r':
                    // Carriage return overwrites current line in interactive shells when no \n follows.
                    FlushBuffer(paragraph, buffer);
                    if (paragraph.Inlines.Count > 0)
                    {
                        paragraph.Inlines.Clear();
                    }
                    break;
                case '\b':
                    FlushBuffer(paragraph, buffer);
                    if (paragraph.Inlines.LastInline is Run lastRun && lastRun.Text.Length > 0)
                    {
                        lastRun.Text = lastRun.Text[..^1];
                        if (lastRun.Text.Length == 0)
                            paragraph.Inlines.Remove(lastRun);
                    }
                    break;
                case '\a':
                    break;
                default:
                    if (!char.IsControl(ch) || ch == '\t')
                        buffer.Append(ch);
                    break;
            }
        }

        FlushBuffer(paragraph, buffer);
    }

    private void FlushBuffer(Paragraph paragraph, StringBuilder buffer)
    {
        if (buffer.Length == 0)
            return;

        paragraph.Inlines.Add(new Run(buffer.ToString())
        {
            Foreground = _currentForeground,
            FontWeight = _isBold ? FontWeights.SemiBold : FontWeights.Normal
        });
        buffer.Clear();
    }

    private static Paragraph EnsureParagraph(FlowDocument document)
    {
        if (document.Blocks.LastBlock is Paragraph p)
            return p;

        p = new Paragraph { Margin = new Thickness(0) };
        document.Blocks.Add(p);
        return p;
    }

    private static void AddLine(FlowDocument doc, params (string Text, Brush Color, bool Bold)[] spans)
    {
        var p = new Paragraph { Margin = new Thickness(0) };
        foreach (var (text, color, bold) in spans)
        {
            if (text.Length == 0) continue;
            p.Inlines.Add(new Run(text)
            {
                Foreground = color,
                FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal
            });
        }
        doc.Blocks.Add(p);
    }

    private static void TrimExcessLines(FlowDocument document, int maxParagraphs)
    {
        while (document.Blocks.Count > maxParagraphs && document.Blocks.FirstBlock != null)
        {
            document.Blocks.Remove(document.Blocks.FirstBlock);
        }
    }

    private static Brush Resolve256Color(int index)
    {
        if (index is >= 0 and <= 15)
            return Ansi16Palette[index];

        if (index is >= 16 and <= 231)
        {
            int c = index - 16;
            byte r = (byte)((c / 36) * 51);
            byte g = (byte)(((c % 36) / 6) * 51);
            byte b = (byte)((c % 6) * 51);
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        if (index is >= 232 and <= 255)
        {
            byte v = (byte)(8 + (index - 232) * 10);
            var brush = new SolidColorBrush(Color.FromRgb(v, v, v));
            brush.Freeze();
            return brush;
        }

        return DefaultForeground;
    }

    private static Brush CreateFrozenBrush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }
}

