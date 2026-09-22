using DocsTagger.Models;
using DocsTagger.Services;
using Xunit;

namespace DocsTagger.Tests
{
    public sealed class TargetClassificationTests
    {
        private readonly PathService _paths = new();

        [Theory]
        [InlineData(@"\\server\share\docs", TargetKind.File)]
        [InlineData(@"C:\\Docs\\file.docx", TargetKind.File)]
        [InlineData("https://example.com/page", TargetKind.Link)]
        [InlineData("www.example.com", TargetKind.Link)]
        [InlineData("Ivan Ivanov", TargetKind.Text)]
        [InlineData("+7 900 000-00-00", TargetKind.Text)]
        [InlineData("", TargetKind.Text)]
        public void Classify_DetectsKind(string value, TargetKind expected)
        {
            Assert.Equal(expected, _paths.Classify(value));
        }

        [Fact]
        public void NormalizeTarget_TrimsQuotesAndKeepsLinks()
        {
            Assert.Equal("https://example.com", _paths.NormalizeTarget(" \"https://example.com\" "));
        }

        [Fact]
        public void GetSuggestedName_ReturnsLastSegmentOrHostPath()
        {
            Assert.Equal("file.docx", _paths.GetSuggestedName(@"C:\\Docs\\file.docx"));
            Assert.Equal("example.com/docs", _paths.GetSuggestedName("https://example.com/docs"));
        }
    }
}