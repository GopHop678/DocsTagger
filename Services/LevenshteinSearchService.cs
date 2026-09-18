using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using DocsTagger.Models;

namespace DocsTagger.Services
{
    /// <summary>
    /// Нечёткий поиск: полосная (banded) реализация расстояния Левенштейна с ранним выходом,
    /// плюс поиск по тегам, наименованию и описанию. Условие — AND по токенам запроса, OR по полям.
    /// </summary>
    public sealed class LevenshteinSearchService : ISearchService
    {
        private const double TagWeight = 1.0;
        private const double NameWeight = 0.9;
        private const double DescriptionWeight = 0.7;

        private static readonly char[] TokenSeparators = { ' ', '\t', '\r', '\n', ',', ';', '|' };
        private static readonly char[] WordSeparators =
        {
            ' ', '\t', '\r', '\n', '.', ',', ';', ':', '-', '_', '(', ')', '[', ']', '/', '\\', '+', '#', '\'', '"'
        };

        private readonly ConcurrentDictionary<(string Left, string Right), int> _cache = new();
        private readonly ILog _log;

        public LevenshteinSearchService(ILog log)
        {
            _log = log;
        }

        /// <inheritdoc />
        public int Distance(string left, string right, int maxDistance)
        {
            if (maxDistance < 0) maxDistance = 0;

            var a = left ?? string.Empty;
            var b = right ?? string.Empty;

            if (string.Equals(a, b, StringComparison.Ordinal)) return 0;
            if (a.Length == 0) return b.Length <= maxDistance ? b.Length : maxDistance + 1;
            if (b.Length == 0) return a.Length <= maxDistance ? a.Length : maxDistance + 1;
            if (Math.Abs(a.Length - b.Length) > maxDistance) return maxDistance + 1;

            var key = string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);
            if (_cache.TryGetValue(key, out var cached))
            {
                return cached;
            }

            var result = ComputeDistance(a, b, maxDistance);

            if (_cache.Count > 200000)
            {
                _cache.Clear();
            }

            _cache[key] = result;
            return result;
        }

        /// <summary>Полосный DP: считаем только диагональ шириной 2*maxDistance + 1.</summary>
        private static int ComputeDistance(string a, string b, int maxDistance)
        {
            var n = a.Length;
            var m = b.Length;
            var infinity = maxDistance + 1;

            var previous = new int[m + 1];
            var current = new int[m + 1];

            for (var j = 0; j <= m; j++)
            {
                previous[j] = j <= maxDistance ? j : infinity;
            }

            for (var i = 1; i <= n; i++)
            {
                var start = Math.Max(1, i - maxDistance);
                var end = Math.Min(m, i + maxDistance);
                var rowMinimum = infinity;

                current[0] = i <= maxDistance ? i : infinity;
                if (start > 1) current[start - 1] = infinity;
                if (end < m) current[end + 1] = infinity;

                for (var j = start; j <= end; j++)
                {
                    var cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    var value = Math.Min(
                        Math.Min(current[j - 1] + 1, previous[j] + 1),
                        previous[j - 1] + cost);

                    current[j] = value;
                    if (value < rowMinimum) rowMinimum = value;
                }

                if (rowMinimum > maxDistance)
                {
                    return infinity;
                }

                var swap = previous;
                previous = current;
                current = swap;
            }

            return previous[m] <= maxDistance ? previous[m] : infinity;
        }

        /// <inheritdoc />
        public IReadOnlyList<DocumentRecord> Search(
            IEnumerable<DocumentRecord> records,
            string query,
            int maxDistance,
            SearchMode mode)
        {
            var source = records?.ToList() ?? new List<DocumentRecord>();
            var tokens = Tokenize(query);

            if (tokens.Count == 0)
            {
                return source.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            }

            var scored = new List<(DocumentRecord Record, double Score)>();

            foreach (var record in source)
            {
                double total = 0;
                var matchedAll = true;

                foreach (var token in tokens)
                {
                    var tokenScore = ScoreToken(record, token, maxDistance, mode);
                    if (tokenScore <= 0)
                    {
                        matchedAll = false;
                        break;
                    }

                    total += tokenScore;
                }

                if (matchedAll)
                {
                    scored.Add((record, total / tokens.Count));
                }
            }

            _log.Info($"Поиск «{query}»: найдено {scored.Count} из {source.Count} (режим {mode}, N={maxDistance})");

            return scored
                .OrderByDescending(x => x.Score)
                .ThenBy(x => x.Record.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(x => x.Record)
                .ToList();
        }

        /// <inheritdoc />
        public IReadOnlyList<string> Suggest(IEnumerable<string> tags, string query, int maxDistance, int limit)
        {
            var all = tags?.Where(t => !string.IsNullOrWhiteSpace(t))
                           .Distinct(StringComparer.CurrentCultureIgnoreCase)
                           .ToList()
                      ?? new List<string>();

            if (string.IsNullOrWhiteSpace(query))
            {
                return all.OrderBy(t => t, StringComparer.CurrentCultureIgnoreCase).Take(limit).ToList();
            }

            var normalized = Normalize(query);

            return all
                .Select(tag => new
                {
                    Tag = tag,
                    Contains = Normalize(tag).Contains(normalized, StringComparison.Ordinal),
                    Distance = Distance(Normalize(tag), normalized, maxDistance)
                })
                .Where(x => x.Contains || x.Distance <= maxDistance)
                .OrderByDescending(x => x.Contains)
                .ThenBy(x => x.Distance)
                .ThenBy(x => x.Tag, StringComparer.CurrentCultureIgnoreCase)
                .Take(limit)
                .Select(x => x.Tag)
                .ToList();
        }

        private double ScoreToken(DocumentRecord record, string token, int maxDistance, SearchMode mode)
        {
            var best = 0.0;

            foreach (var tag in record.Tags)
            {
                best = Math.Max(best, TagWeight * MatchField(Normalize(tag), token, maxDistance, mode));
            }

            var nameScore = MatchField(Normalize(record.Name), token, maxDistance, mode);
            if (nameScore > 0)
            {
                best = Math.Max(best, NameWeight * nameScore);
            }

            best = Math.Max(best, DescriptionWeight * MatchField(Normalize(record.Description), token, maxDistance, mode));
            best = Math.Max(best, DescriptionWeight * MatchField(Normalize(record.UncPath), token, maxDistance, mode));

            return best;
        }

        /// <summary>Сопоставление токена запроса с текстом поля. 0 — нет совпадения, 1 — точное.</summary>
        private double MatchField(string fieldText, string token, int maxDistance, SearchMode mode)
        {
            if (fieldText.Length == 0) return 0;

            if (fieldText.Contains(token, StringComparison.Ordinal))
            {
                return 1.0;
            }

            if (mode == SearchMode.Exact)
            {
                return 0;
            }

            var best = 0.0;
            foreach (var word in fieldText.Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries))
            {
                if (word.Length == 0) continue;

                if (word.Contains(token, StringComparison.Ordinal))
                {
                    best = Math.Max(best, 1.0);
                    continue;
                }

                var distance = Distance(word, token, maxDistance);
                if (distance > maxDistance) continue;

                var longest = Math.Max(word.Length, token.Length);
                var quality = 1.0 - (double)distance / Math.Max(longest, 1);
                best = Math.Max(best, Math.Clamp(quality, 0.0, 1.0));
            }

            return best;
        }

        private static List<string> Tokenize(string? query)
        {
            if (string.IsNullOrWhiteSpace(query)) return new List<string>();

            return query.Split(TokenSeparators, StringSplitOptions.RemoveEmptyEntries)
                        .Select(Normalize)
                        .Where(t => t.Length > 0)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
        }

        /// <summary>Нижний регистр, ё→е, схлопывание пробелов.</summary>
        internal static string Normalize(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return string.Empty;

            var builder = new StringBuilder(text.Length);
            var previousSpace = true;

            foreach (var c in text.Trim())
            {
                var ch = c switch
                {
                    'ё' => 'е',
                    'Ё' => 'Е',
                    _ => char.ToLowerInvariant(c)
                };

                if (char.IsWhiteSpace(ch))
                {
                    if (previousSpace) continue;
                    previousSpace = true;
                    builder.Append(' ');
                    continue;
                }

                previousSpace = false;
                builder.Append(ch);
            }

            return builder.ToString().Trim();
        }
    }
}