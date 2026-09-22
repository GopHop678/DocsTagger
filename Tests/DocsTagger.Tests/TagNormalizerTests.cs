using DocsTagger.Services;
using Xunit;

namespace DocsTagger.Tests
{
    public sealed class TagNormalizerTests
    {
        [Theory]
        [InlineData("Важно", "важно")]
        [InlineData("Важно Сейчас", "важно_сейчас")]
        [InlineData("  multi   space ", "multi_space")]
        [InlineData("#Отчёты,", "отчёты")]
        [InlineData("___tag___", "tag")]
        [InlineData("a;;b", "ab")]
        [InlineData(null, "")]
        public void Normalize_AppliesLowercaseAndUnderscores(string? input, string expected)
        {
            Assert.Equal(expected, TagNormalizer.Normalize(input));
        }

        [Fact]
        public void Normalize_TrimsTo64Chars()
        {
            Assert.Equal(64, TagNormalizer.Normalize(new string((char)97, 80)).Length);
        }

        [Fact]
        public void Split_SplitsOnCommaAndSemicolon()
        {
            Assert.Equal(new[] { "a", "b", "c" }, TagNormalizer.Split("a,b;c"));
            Assert.Empty(TagNormalizer.Split("   "));
        }
    }
}
