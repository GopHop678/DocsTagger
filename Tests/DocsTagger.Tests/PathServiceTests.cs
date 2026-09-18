using DocsTagger.Services;
using Xunit;

namespace DocsTagger.Tests
{
    /// <summary>Проверки нормализации путей.</summary>
    public sealed class PathServiceTests
    {
        private readonly PathService _paths = new();

        [Theory]
        [InlineData(@"\\server\share\Docs\file.docx", @"\\server\share\Docs\file.docx")]
        [InlineData(@"\\server\share\Docs\", @"\\server\share\Docs")]
        [InlineData(@"\\server\\share\\Docs\\\\file.docx", @"\\server\share\Docs\file.docx")]
        [InlineData(@"//server/share/Docs/file.docx", @"\\server\share\Docs\file.docx")]
        [InlineData(@"  ""C:\Temp\file.docx""  ", @"C:\Temp\file.docx")]
        [InlineData(@"C:\Temp\", @"C:\Temp")]
        public void Normalize_BringsPathToCanonicalForm(string input, string expected)
        {
            Assert.Equal(expected, _paths.Normalize(input));
        }

        [Fact]
        public void Normalize_KeepsDriveRoot()
        {
            Assert.Equal(@"C:\", _paths.Normalize(@"C:\"));
        }

        [Theory]
        [InlineData(@"\\server\share\file.docx", true)]
        [InlineData(@"C:\Temp\file.docx", true)]
        [InlineData(@"share\file.docx", false)]
        [InlineData(@"", false)]
        public void IsAbsolutePath_DetectsUncAndDrivePaths(string input, bool expected)
        {
            Assert.Equal(expected, _paths.IsAbsolutePath(input));
        }

        [Fact]
        public void MakeKey_IsCaseInsensitiveAndIgnoresTrailingSlash()
        {
            var first = _paths.MakeKey(@"\\SERVER\Share\Docs\File.docx");
            var second = _paths.MakeKey(@"\\server\share\docs\file.docx\");

            Assert.Equal(first, second);
        }

        [Theory]
        [InlineData(@"\\server\share\Docs\file.docx", "file.docx")]
        [InlineData(@"\\server\share\Docs\", "Docs")]
        [InlineData(@"C:\Temp", "Temp")]
        public void GetName_ReturnsLastSegment(string input, string expected)
        {
            Assert.Equal(expected, _paths.GetName(input));
        }

        [Fact]
        public void Exists_IsFalseForMissingPath()
        {
            Assert.False(_paths.Exists(@"\\nonexistent-server-xyz\share\file.docx"));
        }
    }
}