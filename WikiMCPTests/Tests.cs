using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.RegularExpressions;
using Moq;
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

        // Class-level counters for simulating sequential HTTP calls in tests
        private static int _callCounter1 = 0;
        private static int _callCounter2 = 0;
        private static int _callCounter3 = 0;
        private static int _callCounter4 = 0;

        [Fact]
        public async Task Execute_ValidTitle_ReturnsResult()
        {
            // Arrange - mock the Wikipedia API response for "Albert Einstein"
            var validResponse = @"{" +
                "\"query\":{\"pages\":{\"578169\":{\"title\":\"Albert Einstein\",\"extract\":\"Albert Einstein was a German-born theoretical physicist, widely acknowledged to be one of the greatest and most influential scientists of all time. Best known for his mass-energy equivalence formula E=mc2, which has been called the world's most famous equation. He published its derivation in 1905 as part of his annus mirabilis (miracle year) papers, one of which also introduced the concept of a photon.\",\"fullurl\":\"https://en.wikipedia.org/wiki/Albert_Einstein?action=edit&title=Albert%20Einstein\",\"pageid\":\"578169\"}},\"batchcomplete\":true}}";

            var mockHttpClient = new Mock<HttpClient>(MockBehavior.Loose);
            // Match on the URL pattern without using It.IsAny<T>() - use positional parameter
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), 
                                              It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(validResponse, System.Text.Encoding.UTF8, "application/json")
                });

            var command = new LookUpCommand(mockHttpClient.Object);

            // Act
            var result = await command.Execute("Albert Einstein");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Albert Einstein", result.Title);
        }

        [Fact]
        public async Task Execute_SlugFallback_ReturnsResult()
        {
            // Arrange - 404 for exact title, then success for slug-based lookup
            var firstResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var secondResponse = @"{" +
                "\"query\":{\"pages\":{\"7593\":{\"title\":\"Harry Potter (character)\",\"slug\":\"harry-potter-character\",\"extract\":\"Harry Potter is a fictional character in the Harry Potter book series written by British author J. K. Rowling. He is the title protagonist of the seven-book series and its film adaptations, as well as the companion books, stories and games set before or during the time of the main story.\",\"fullurl\":\"https://en.wikipedia.org/wiki/Harry_Potter_(character)?action=edit&title=Harry%20Potter%20(character)\",\"pageid\":\"7593\"}},\"batchcomplete\":true}}";

            var mockHttpClient = new Mock<HttpClient>(MockBehavior.Loose);
            
            // Use a class-level counter to simulate sequential responses (Moq 4.x compatible)
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), It.IsAny<CancellationToken>()))
                .Returns(() => {
                    var response = (++_callCounter1 <= 1) ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(firstResponse, System.Text.Encoding.UTF8, "application/json") } :
                                                                    new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(secondResponse, System.Text.Encoding.UTF8, "application/json") };
                    return Task.FromResult(response);
                });

            var command = new LookUpCommand(mockHttpClient.Object);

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
            
            var mockHttpClient = new Mock<HttpClient>();
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), 
                                              It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(missingResponse, System.Text.Encoding.UTF8, "application/json")
                });

            var command = new LookUpCommand(mockHttpClient.Object);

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

            var mockHttpClient = new Mock<HttpClient>();
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), 
                                              It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(noExtractResponse, System.Text.Encoding.UTF8, "application/json")
                });

            var command = new LookUpCommand(mockHttpClient.Object);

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

            var mockHttpClient = new Mock<HttpClient>();
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), 
                                              It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(emptyExtractResponse, System.Text.Encoding.UTF8, "application/json")
                });

            var command = new LookUpCommand(mockHttpClient.Object);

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

            var mockHttpClient = new Mock<HttpClient>();
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), 
                                              It.IsAny<CancellationToken>()))
                .ReturnsAsync(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new StringContent(nonStringExtractResponse, System.Text.Encoding.UTF8, "application/json")
                });

            var command = new LookUpCommand(mockHttpClient.Object);

            // Act
            var result = await command.Execute("Photosynthesis");

            // Assert - title is used since extract is not a string
            Assert.NotNull(result);
            Assert.Equal("Photosynthesis", result.Title);
        }

        [Fact]
        public async Task Execute_SpacesInTitle_TrimsAndLooksUp()
        {
            // Arrange - spaces get trimmed, lookup succeeds with slug fallback
            var firstResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var secondResponse = @"{" +
                "\"query\":{\"pages\":{\"52038\":{\"title\":\"Photosynthesis\",\"slug\":\"photosynthesis\",\"extract\":\"Photosynthesis is the process by which green plants and some other organisms use sunlight to synthesize foods with carbon dioxide and water.\",\"fullurl\":\"https://en.wikipedia.org/wiki/Photosynthesis?action=edit&title=Photosynthesis\",\"pageid\":\"52038\"}},\"batchcomplete\":true}}";

            var mockHttpClient = new Mock<HttpClient>(MockBehavior.Loose);
            
            // Use a class-level counter to simulate sequential responses (Moq 4.x compatible)
            _callCounter3 = 0;
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), It.IsAny<CancellationToken>()))
                .Returns(() => {
                    var response = (++_callCounter3 <= 1) ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(firstResponse, System.Text.Encoding.UTF8, "application/json") } :
                                                                    new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(secondResponse, System.Text.Encoding.UTF8, "application/json") };
                    return Task.FromResult(response);
                });

            var command = new LookUpCommand(mockHttpClient.Object);

            // Act - title with leading and trailing spaces gets trimmed
            var result = await command.Execute("  Photosynthesis  ");

            // Assert
            Assert.NotNull(result);
            Assert.Equal("Photosynthesis", result.Title);
        }

        [Fact]
        public async Task Execute_BothExactAndSlugLookupsFail_ReturnsNoResult()
        {
            // Arrange - both exact and slug lookups return empty pages (no match)
            var firstResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var secondResponse = @"{" +
                "\"query\":{\"pages\":{},\"batchcomplete\":true}}";

            var mockHttpClient = new Mock<HttpClient>(MockBehavior.Loose);
            
            // Use a class-level counter to simulate sequential responses (Moq 4.x compatible)
            _callCounter4 = 0;
            mockHttpClient.Setup(x => x.GetAsync(It.Is<string>(s => IsWikiApiUrl(s)), It.IsAny<CancellationToken>()))
                .Returns(() => {
                    var response = (++_callCounter4 <= 1) ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(firstResponse, System.Text.Encoding.UTF8, "application/json") } :
                                                                    new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(secondResponse, System.Text.Encoding.UTF8, "application/json") };
                    return Task.FromResult(response);
                });

            var command = new LookUpCommand(mockHttpClient.Object);

            // Act - no match found on either lookup attempt
            var result = await command.Execute("UnknownPerson12345");

            // Assert
            Assert.Null(result);
        }
    }
}