using System.Text.RegularExpressions;

namespace SistemKontrolMerkezi.Services;

/// <summary>
/// ANSI kaçış dizilerini temizleyerek Winget (`list`, `search`, `upgrade`) ve
/// Microsoft Store (`--source msstore`) tablo çıktılarını başlık konumları ve
/// akıllı belirteç (token) ayrıştırmasıyla güvenle okur.
/// </summary>
internal static partial class WingetTableParser
{
    internal sealed record TableRow(
        string Name,
        string Id,
        string Col3,
        string Col4,
        string Source,
        bool IdWasTruncated);

    private static readonly HashSet<string> UnknownTokens = new(StringComparer.OrdinalIgnoreCase)
    {
        "Unknown",
        "Bilinmiyor",
        "Bilinmeyen",
        "Desconhecido",
        "Unbekannt",
        "Inconnu"
    };

    private static readonly HashSet<string> HeaderAndSourceNoise = new(StringComparer.OrdinalIgnoreCase)
    {
        "Name", "Ad", "Id", "Kimlik", "Version", "Sürüm", "Available", "Kullanılabilir",
        "Match", "Eşleşme", "Source", "Kaynak", "winget", "msstore"
    };

    [GeneratedRegex(@"\s{2,}", RegexOptions.Compiled)]
    private static partial Regex MultiSpaceSplitRegex();

    [GeneratedRegex(@"(?<!\S)([a-zA-Z0-9][a-zA-Z0-9._+-]*\.[a-zA-Z0-9._+-]+)(?!\S)", RegexOptions.Compiled)]
    private static partial Regex DottedPackageIdTokenRegex();

    [GeneratedRegex(@"(?<!\S)(9[A-Z0-9]{11}|XP[A-Z0-9]{10,12})(?!\S)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex CanonicalStoreIdTokenRegex();

    [GeneratedRegex(@"^\d+(?:\.\d+)*([._-][a-zA-Z0-9._-]+)?$", RegexOptions.Compiled)]
    private static partial Regex VersionTokenWithoutSpacesRegex();

    [GeneratedRegex(@"^v\d+(\.\d+)+.*$|^r\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex PrefixedVersionRegex();

    public static bool IsSeparatorLine(string line) =>
        line.Length >= 12 && line.All(c => c == '-');

    public static bool IsVersionLikeToken(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        string trimmed = token.Trim();
        if (UnknownTokens.Contains(trimmed))
        {
            return true;
        }

        if ((trimmed[0] == '<' || trimmed[0] == '>') && trimmed.Length > 1)
        {
            trimmed = trimmed[1..].TrimStart();
            if (UnknownTokens.Contains(trimmed))
            {
                return true;
            }
        }

        return trimmed.Length > 0
            && (char.IsDigit(trimmed[0]) || PrefixedVersionRegex().IsMatch(trimmed));
    }

    public static bool LooksLikeNumericVersionNotPackageId(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        string trimmed = token.Trim();
        return char.IsDigit(trimmed[0]) && VersionTokenWithoutSpacesRegex().IsMatch(trimmed);
    }

    public static List<TableRow> Parse(
        string rawOutput,
        Func<string, bool> isValidId,
        bool isStore,
        string? expectedSource = null)
    {
        var rows = new List<TableRow>();
        if (string.IsNullOrWhiteSpace(rawOutput))
        {
            return rows;
        }

        string[] rawLines = rawOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var lines = new string[rawLines.Length];
        for (int i = 0; i < rawLines.Length; i++)
        {
            lines[i] = WingetCommandResults.StripAnsi(rawLines[i]).TrimEnd();
        }

        bool inTable = false;
        List<int>? colStarts = null;
        string? prevNonEmpty = null;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (IsSeparatorLine(line))
            {
                // Ayırıcı satır yalnızca geçerli bir başlık satırını hemen takip ediyorsa tabloyu başlatır
                // (aynı çıktıda birden fazla tablo varsa ikinci tabloyu da yeniden algılar).
                if (prevNonEmpty is not null && TryParseHeaderColumns(prevNonEmpty, out var detectedStarts))
                {
                    inTable = true;
                    colStarts = detectedStarts;
                }
                else
                {
                    inTable = false;
                    colStarts = null;
                }

                prevNonEmpty = null;
                continue;
            }

            if (!inTable)
            {
                prevNonEmpty = line;
                continue;
            }

            // Tablo dışı özet / footer satırına gelindiyse (ör. "2 upgrades available." / "The following packages...")
            // yeni tablo başlığına kadar bekle, ancak geçerli başlık olabilir diye prevNonEmpty olarak sakla.
            if (TryParseRow(lines[i], colStarts, isValidId, isStore, expectedSource, out var parsedRow))
            {
                rows.Add(parsedRow);
                prevNonEmpty = null;
            }
            else
            {
                prevNonEmpty = line;
            }
        }

        return rows;
    }

    private static bool TryParseHeaderColumns(string headerLine, out List<int> starts)
    {
        starts = [];
        string trimmed = headerLine.TrimStart();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return false;
        }

        // Başlık sütunları en az 2 boşlukla ayrılmış en az 2 (genelde 3-5) başlıktan oluşur.
        int leadOffset = headerLine.Length - trimmed.Length;
        var parts = MultiSpaceSplitRegex().Split(trimmed);
        if (parts.Length < 3)
        {
            return false;
        }

        int searchFrom = leadOffset;
        foreach (string col in parts)
        {
            if (string.IsNullOrWhiteSpace(col))
            {
                continue;
            }

            int idx = headerLine.IndexOf(col, searchFrom, StringComparison.Ordinal);
            if (idx < 0)
            {
                return false;
            }

            starts.Add(idx);
            searchFrom = idx + col.Length;
        }

        return starts.Count >= 3;
    }

    private static bool TryParseRow(
        string rawLine,
        List<int>? colStarts,
        Func<string, bool> isValidId,
        bool isStore,
        string? expectedSource,
        out TableRow row)
    {
        row = default!;
        string line = rawLine.Trim();
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith("---", StringComparison.Ordinal))
        {
            return false;
        }

        // 1) Çoklu boşluk bölmesiyle satırı kontrol et
        string[] parts = MultiSpaceSplitRegex().Split(line);
        if (parts.Length >= 3)
        {
            string colName = parts[0].Trim();
            string colId = parts[1].Trim();
            if (IsAcceptableId(colId, isValidId, isStore))
            {
                string col3 = parts.Length >= 3 ? parts[2].Trim() : string.Empty;
                string col4 = parts.Length >= 4 ? parts[3].Trim() : string.Empty;
                string source = parts.Length >= 5 ? parts[4].Trim() : string.Empty;

                // Bazı 3-4 sütunlu tablolarda son sütun Source'tur (ör. Name | Id | Version | Source)
                if (parts.Length == 3 && IsKnownSource(col3))
                {
                    source = col3;
                    col3 = string.Empty;
                }
                else if (parts.Length == 4 && IsKnownSource(col4))
                {
                    source = col4;
                    col4 = string.Empty;
                }
                else if (parts.Length == 4 && IsKnownSource(col3))
                {
                    // Bozuk sütun hizası yoksa normalde col3 versiyon olur
                }

                // Eğer Version ve Available tek boşlukla birleştiyse parçala
                if (parts.Length == 4
                    && string.IsNullOrEmpty(col4)
                    && !string.IsNullOrEmpty(source)
                    && TrySplitVersionPair(col3, out string v1, out string v2))
                {
                    col3 = v1;
                    col4 = v2;
                }

                if (MatchesExpectedSource(source, expectedSource))
                {
                    row = new TableRow(
                        string.IsNullOrWhiteSpace(colName) ? colId : colName,
                        colId,
                        col3,
                        col4,
                        source,
                        IdWasTruncated: false);
                    return true;
                }
            }
        }

        // 2) Başlık sütun konumlarını kullanarak dilimlemeyi dene (uzun sürüm/adlar tek boşluk bıraktığında, ancak kelime ortasından bölmeyerek)
        if (colStarts is { Count: >= 3 }
            && rawLine.Length > colStarts[1]
            && (colStarts[1] == 0 || char.IsWhiteSpace(rawLine[colStarts[1] - 1]) || char.IsWhiteSpace(rawLine[colStarts[1]])))
        {
            string SliceCol(int index)
            {
                int start = colStarts[index];
                if (start >= rawLine.Length)
                {
                    return string.Empty;
                }

                int end = index + 1 < colStarts.Count ? Math.Min(rawLine.Length, colStarts[index + 1]) : rawLine.Length;
                return end > start ? rawLine[start..end].Trim() : string.Empty;
            }

            string sliceName = rawLine[..Math.Min(rawLine.Length, colStarts[1])].Trim();
            string sliceId = SliceCol(1);
            if (!string.IsNullOrWhiteSpace(sliceName) && IsAcceptableId(sliceId, isValidId, isStore))
            {
                string slice3 = colStarts.Count > 2 ? SliceCol(2) : string.Empty;
                string slice4 = colStarts.Count > 3 ? SliceCol(3) : string.Empty;
                string slice5 = colStarts.Count > 4 ? SliceCol(4) : string.Empty;

                if (colStarts.Count == 4 && IsKnownSource(slice4))
                {
                    slice5 = slice4;
                    slice4 = string.Empty;
                }

                if (MatchesExpectedSource(slice5, expectedSource))
                {
                    row = new TableRow(sliceName, sliceId, slice3, slice4, slice5, IdWasTruncated: false);
                    return true;
                }
            }
        }

        // 3) Akıllı belirteç (token) geri dönüşü: Name ve Id arasında tek boşluk olan durumlar (sağdan sola tarayarak ad içindeki noktaları ele)
        Regex idRegex = isStore ? CanonicalStoreIdTokenRegex() : DottedPackageIdTokenRegex();
        MatchCollection matches = idRegex.Matches(line);
        for (int k = matches.Count - 1; k >= 0; k--)
        {
            Match m = matches[k];
            string id = m.Groups[1].Value;
            if (m.Index <= 0 || !IsAcceptableId(id, isValidId, isStore))
            {
                continue;
            }

            string name = line[..m.Index].Trim();
            if (string.IsNullOrWhiteSpace(name) || name.EndsWith(':'))
            {
                continue;
            }

            string tail = line[(m.Index + id.Length)..].Trim();
            var tailTokens = TokenizeTailPreservingComparators(tail);

            string col3 = string.Empty;
            string col4 = string.Empty;
            string source = string.Empty;

            if (tailTokens.Count > 0 && IsKnownSource(tailTokens[^1]))
            {
                source = tailTokens[^1];
                tailTokens.RemoveAt(tailTokens.Count - 1);
            }

            if (tailTokens.Count >= 1)
            {
                col3 = tailTokens[0];
            }

            if (tailTokens.Count >= 2)
            {
                col4 = tailTokens[1];
            }

            // En azından boş tail veya ilk tail belirtecinin gerçek sürüm/bilinmeyen token olması gerekir
            // (uygulama adındaki 'ASP.NET Core ... winget' gibi noktalı kelimelerin Id sanılmasını önler)
            bool plausibleTail = tailTokens.Count == 0 || IsVersionLikeToken(col3);
            if (!plausibleTail)
            {
                continue;
            }

            if (MatchesExpectedSource(source, expectedSource))
            {
                row = new TableRow(name, id, col3, col4, source, IdWasTruncated: false);
                return true;
            }
        }

        return false;
    }

    private static List<string> TokenizeTailPreservingComparators(string tail)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(tail))
        {
            return result;
        }

        string[] rawTokens = tail.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int i = 0; i < rawTokens.Length; i++)
        {
            string tok = rawTokens[i].Trim();
            if ((tok == "<" || tok == ">") && i + 1 < rawTokens.Length)
            {
                result.Add($"{tok} {rawTokens[++i].Trim()}");
            }
            else
            {
                result.Add(tok);
            }
        }

        return result;
    }

    private static bool TrySplitVersionPair(string combined, out string first, out string second)
    {
        first = string.Empty;
        second = string.Empty;
        var tokens = TokenizeTailPreservingComparators(combined);
        if (tokens.Count == 2 && IsVersionLikeToken(tokens[0]) && IsVersionLikeToken(tokens[1]))
        {
            first = tokens[0];
            second = tokens[1];
            return true;
        }
        return false;
    }

    private static bool IsAcceptableId(string id, Func<string, bool> isValidId, bool isStore)
    {
        if (string.IsNullOrWhiteSpace(id)
            || id.EndsWith('…')
            || HeaderAndSourceNoise.Contains(id)
            || UnknownTokens.Contains(id)
            || LooksLikeNumericVersionNotPackageId(id))
        {
            return false;
        }

        if (!isValidId(id) || !id.Any(char.IsLetter))
        {
            return false;
        }

        if (isStore)
        {
            // Store çıktılarında kimlik ya standart 9.../XP... formatında olmalı ya da en azından versiyon/sıradan kelime olmamalı
            return CanonicalStoreIdTokenRegex().IsMatch(id) || id.Contains('.');
        }

        return true;
    }

    private static bool IsKnownSource(string token) =>
        string.Equals(token, "winget", StringComparison.OrdinalIgnoreCase)
        || string.Equals(token, "msstore", StringComparison.OrdinalIgnoreCase);

    private static bool MatchesExpectedSource(string parsedSource, string? expectedSource)
    {
        if (string.IsNullOrWhiteSpace(expectedSource) || string.IsNullOrWhiteSpace(parsedSource))
        {
            return true;
        }

        return string.Equals(parsedSource, expectedSource, StringComparison.OrdinalIgnoreCase);
    }
}
