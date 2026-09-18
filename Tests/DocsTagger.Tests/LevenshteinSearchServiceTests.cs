using System.Collections.Generic;
using DocsTagger.Models;
using DocsTagger.Services;
using Xunit;

namespace DocsTagger.Tests
{
    /// <summary>Проверки нечёткого поиска и расстояния Левенштейна.</summary>
    public sealed class LevenshteinSearchServiceTests
    {
        private readonly LevenshteinSearchService _search = new(new FakeLog());

        [Theory]
        [InlineData("отчот", "отчет", 1)]
        [InlineData("отчет", "отчет", 0)]
        [InlineData("кот", "код", 1)]
        [InlineData("abc", "abcde", 2)]
        [InlineData("", "abc", 3)]
        public void Distance_ReturnsExpectedValue(string left, string right, int expected)
        {
            var actual = _search.Distance(left, right, 5);

            Assert.Equal(expected, actual);
        }

        [Fact]
        public void Distance_AboveThreshold_IsCutOff()
        {
            var actual = _search.Distance("abcdef", "xyzuvw", 1);

            Assert.True(actual > 1, "расстояние должно превышать порог");
        }

        [Fact]
        public void Search_FindsRecordByTypoInName()
        {
            var records = new List<DocumentRecord>
            {
                new DocumentRecord { Name = "Отчёт 2026.docx", Tags = { "отчёты" } },
                new DocumentRecord { Name = "Смета.xlsx", Tags = { "финансы" } }
            };

            var found = _search.Search(records, "отчот", 1, SearchMode.Fuzzy);

            Assert.Single(found);
            Assert.Equal("Отчёт 2026.docx", found[0].Name);
        }

        [Fact]
        public void Search_ExactMode_DoesNotMatchTypos()
        {
            var records = new List<DocumentRecord>
            {
                new DocumentRecord { Name = "Отчёт 2026.docx" }
            };

            var found = _search.Search(records, "отчот", 1, SearchMode.Exact);

            Assert.Empty(found);
        }

        [Fact]
        public void Search_RequiresAllQueryTokens()
        {
            var records = new List<DocumentRecord>
            {
                new DocumentRecord { Name = "Отчёт 2026.docx", Tags = { "бухгалтерия" } },
                new DocumentRecord { Name = "Отчёт 2027.docx", Tags = { "маркетинг" } }
            };

            var found = _search.Search(records, "отчет маркетинг", 1, SearchMode.Fuzzy);

            Assert.Single(found);
            Assert.Equal("Отчёт 2027.docx", found[0].Name);
        }

        [Fact]
        public void Search_MatchesByTagAndDescription()
        {
            var records = new List<DocumentRecord>
            {
                new DocumentRecord { Name = "Договор.pdf", Tags = { "Юридические" } },
                new DocumentRecord { Name = "Письмо.docx", Description = "юридическая переписка" },
                new DocumentRecord { Name = "Смета.xlsx" }
            };

            var byTag = _search.Search(records, "юридические", 0, SearchMode.Fuzzy);
            var byDescription = _search.Search(records, "переписка", 1, SearchMode.Fuzzy);

            Assert.Single(byTag);
            Assert.Equal("Договор.pdf", byTag[0].Name);
            Assert.Single(byDescription);
            Assert.Equal("Письмо.docx", byDescription[0].Name);
        }

        [Fact]
        public void Search_EmptyQuery_ReturnsEverythingSortedByName()
        {
            var records = new List<DocumentRecord>
            {
                new DocumentRecord { Name = "Бета.docx" },
                new DocumentRecord { Name = "Альфа.docx" }
            };

            var found = _search.Search(records, "   ", 1, SearchMode.Fuzzy);

            Assert.Equal(2, found.Count);
            Assert.Equal("Альфа.docx", found[0].Name);
        }

        [Fact]
        public void Search_TagsHaveHigherPriorityThanDescription()
        {
            var records = new List<DocumentRecord>
            {
                new DocumentRecord { Name = "Первыи.docx", Tags = { "проект" } },
                new DocumentRecord { Name = "Второй.docx", Description = "проект" }
            };

            var found = _search.Search(records, "проект", 0, SearchMode.Fuzzy);

            Assert.Equal(2, found.Count);
            Assert.Equal("Первыи.docx", found[0].Name);
        }

        [Fact]
        public void Suggest_ReturnsCloseTagsFirst()
        {
            var tags = new List<string> { "Отчёты", "Проекты", "Отчётность" };

            var suggestions = _search.Suggest(tags, "отчот", 2, 5);

            Assert.NotEmpty(suggestions);
            Assert.Contains("Отчёты", suggestions);
        }
    }
}