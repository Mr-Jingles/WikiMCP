using System;
using System.Net.Http;
using Xunit;
using WikiMCP.Services.Commands;

namespace WikiMCPTests
{
    public class LookUpCommandTests
    {
        private static readonly string BaseUrl = "https://en.wikipedia.org/w/api.php";

        /// <summary>
        /// Matches the URL pattern used by LookUpCommand: base?action=query&format=json&origin=0&prop=extracts|pageimages&titles=<title>
        /// </summary>
        private static bool IsWikiApiUrl(string url)
        {
            return url.StartsWith(BaseUrl, StringComparison.Ordinal);
        }

        [Fact]
        public async Task Execute_ValidTitle_ReturnsResult()
        {
            // Arrange - mock the Wikipedia API response for "Albert Einstein"
            var validResponse = @"{" +
                "\"query\":{\"pages\":{\"578169\":{\"title\":\"Albert Einstein\",\"extract\":\"Albert Einstein was a German-born theoretical physicist, widely acknowledged to be one of the greatest and most influential scientists of all time. Best known for his mass-energy equivalence formula E=mc2, which has been called the world's most famous equation. He published its derivation in 1905 as part of his annus mirabilis (miracle year) papers, one of which also introduced the concept of a photon.\",\"fullurl\":\"https://en.wikipedia.org/wiki/Albert_Einstein?action=edit&title=Albert%20Einstein\",\"pageid\":\"578169\"}},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            factory.SetResponse(BaseUrl, 200,validResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act
            var result = await command.Execute("Albert Einstein");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Albert Einstein", result.Title);
        }

        [Fact]
        public async Task Execute_SlugFallback_ReturnsResult()
        {
            int _callCounter = 0;

            // Arrange - 404 for exact title, then success for slug-based lookup
            var firstResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var secondResponse = @"{" +
                "\"query\":{\"pages\":{\"7593\":{\"title\":\"Harry Potter (character)\",\"slug\":\"harry-potter-character\",\"extract\":\"Harry Potter is a fictional character in the Harry Potter book series written by British author J. K. Rowling. He is the title protagonist of the seven-book series and its film adaptations, as well as the companion books, stories and games set before or during the time of the main story.\",\"fullurl\":\"https://en.wikipedia.org/wiki/Harry_Potter_(character)?action=edit&title=Harry%20Potter%20(character)\",\"pageid\":\"7593\"}},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            
            // Setup first call (fails) and second call (succeeds with slug match)
            factory.SetResponse(BaseUrl + "?titles=Harry+Potter+(character)&action=query&format=json&origin=0", 404, firstResponse);
            factory.SetResponse(BaseUrl + "?titles=harry-potter-character&action=query&format=json&origin=0", 200, secondResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act - lookup via slug fallback (2 calls: first fails with empty pages, second succeeds)
            var result = await command.Execute("Harry Potter (character)");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("harry-potter-character", result.Slug);
        }

        [Fact]
        public async Task Execute_MissingPage_ReturnsNull()
        {
            // Arrange - page not found (empty pages)
            var missingResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            factory.SetResponse(BaseUrl, 200, missingResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act & Assert - returns null when page is not found (no slug fallback match either)
            var result = await command.Execute("Quantum Mechanics");

            // After both exact and slug lookups fail, return null
            Assert.Null(result);
        }

        [Fact]
        public async Task Execute_NoExtract_ReturnsTitleOnly()
        {
            // Arrange - extract field is null (no "extract" property)
            var noExtractResponse = @"{" +
                "\"query\":{\"pages\":{\"52038\":{\"title\":\"Photosynthesis\",\"fullurl\":\"https://en.wikipedia.org/wiki/Photosynthesis?action=edit&title=Photosynthesis\",\"pageid\":\"52038\"}},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            factory.SetResponse(BaseUrl + "?titles=Photosynthesis&action=query&format=json&origin=0", 200, noExtractResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act
            var result = await command.Execute("Photosynthesis");

            // Assert - title is returned since extract is null
            Assert.NotNull(result);
            Assert.Equal("Photosynthesis", result.Title);
        }

        [Fact]
        public async Task Execute_EmptyExtract_ReturnsTitleOnly()
        {
            // Arrange - extract field is empty string
            var emptyExtractResponse = @"{" +
                "\"query\":{\"pages\":{\"52038\":{\"title\":\"Photosynthesis\",\"extract\":\"\",\"fullurl\":\"https://en.wikipedia.org/wiki/Photosynthesis?action=edit&title=Photosynthesis\",\"pageid\":\"52038\"}},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            factory.SetResponse(BaseUrl + "?titles=Photosynthesis&action=query&format=json&origin=0", 200, emptyExtractResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act
            var result = await command.Execute("Photosynthesis");

            // Assert - empty extract is treated as title-only
            Assert.NotNull(result);
            Assert.Equal("Photosynthesis", result.Title);
        }

        [Fact]
        public async Task Execute_NonStringExtract_UsesTitleAsResult()
        {
            // Arrange - extract field is a number instead of string
            var nonStringExtractResponse = @"{" +
                "\"query\":{\"pages\":{\"52038\":{\"title\":\"Photosynthesis\",\"extract\":12345,\"fullurl\":\"https://en.wikipedia.org/wiki/Photosynthesis?action=edit&title=Photosynthesis\",\"pageid\":\"52038\"}},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            factory.SetResponse(BaseUrl + "?titles=Photosynthesis&action=query&format=json&origin=0", 200, nonStringExtractResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act
            var result = await command.Execute("Photosynthesis");

            // Assert - title is used since extract is not a string
            Assert.NotNull(result);
            Assert.Equal("Photosynthesis", result.Title);
        }

        [Fact]
        public async Task Execute_SpacesInTitle_TrimsAndLooksUp()
        {
            int _callCounter = 0;

            // Arrange - spaces get trimmed, lookup succeeds with slug fallback
            var firstResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var secondResponse = @"{" +
                "\"query\":{\"pages\":{\"52038\":{\"title\":\"Photosynthesis\",\"slug\":\"photosynthesis\",\"extract\":\"Photosynthesis is the process by which green plants and some other organisms use sunlight to synthesize foods with carbon dioxide and water.\",\"fullurl\":\"https://en.wikipedia.org/wiki/Photosynthesis?action=edit&title=Photosynthesis\",\"pageid\":\"52038\"}},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();

            // First call: exact "  Photosynthesis  " fails (empty pages)
            factory.SetResponse(BaseUrl + "?titles=%2B%2BPhotosynthesis%2B%2B&action=query&format=json&origin=0", 404, firstResponse);
            
            // Second call: trimmed title "Photosynthesis" succeeds with slug match
            var secondUrl = BaseUrl.Replace("http://", "https://") + "?titles=Photosynthesis&action=query&format=json&origin=0";
            factory.SetResponse(secondUrl, 200, secondResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act - title with leading and trailing spaces gets trimmed
            var result = await command.Execute("  Photosynthesis  ");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Photosynthesis", result.Title);
        }

        [Fact]
        public async Task Execute_BothExactAndSlugLookupsFail_ReturnsNoResult()
        {
            int _callCounter = 0;

            // Arrange - both exact and slug lookups return empty pages (no match)
            var firstResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var secondResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var factory = new MockHttpClientFactory();
            factory.SetResponse(BaseUrl, 200, firstResponse);

            // Second call also fails (no match found)
            factory.SetResponse(BaseUrl + "?titles=UnknownPerson12345&action=query&format=json&origin=0", 404, secondResponse);

            var command = new LookUpCommand(factory.CreateClient("default"));

            // Act - no match found on either lookup attempt
            var result = await command.Execute("UnknownPerson12345");

            // Assert
            Assert.Null(result);
        }
    }
}
