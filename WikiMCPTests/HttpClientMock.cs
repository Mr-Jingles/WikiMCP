using System;
using System.Net.Http;
using System.Net;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WikiMCPTests
{
    /// <summary>
    /// A mock HTTP client factory that allows setting up mock responses for specific URLs.
    /// Mocked responses are matched by URL pattern (full URL or base path).
    /// </summary>
    public class MockHttpClientFactory
    {
        private readonly System.Collections.Generic.Dictionary<string, HttpResponseMessage> _responses = new();

        /// <summary>
        /// Sets a mock response for a specific URL. The urlPattern can be:
        /// - A full URL for exact matching (e.g., "?titles=...&action=query...")
        /// - Just the base path to match any request to that host
        /// </summary>
        public void SetResponse(string urlPattern, int statusCode, string content)
        {
            if (_responses.ContainsKey(urlPattern))
                throw new InvalidOperationException($"URL pattern already set: {urlPattern}");

            var response = new HttpResponseMessage((HttpStatusCode)statusCode);
            response.Content = new StringContent(content, System.Text.Encoding.UTF8, "application/json");
            _responses[urlPattern] = response;
        }

        public MockHttpClient CreateClient(string baseUrl)
        {
            return new MockHttpClient(baseUrl ?? "https://en.wikipedia.org/w/api.php", _responses);
        }
    }

    /// <summary>
    /// A mock HTTP client that supports URL-pattern-based mocking.
    /// Requests matching a stored pattern get the mocked response; others pass through to real HTTP.
    /// </summary>
    public class MockHttpClient : HttpClient
    {
        private readonly Uri _baseUrl;
        private readonly Dictionary<string, HttpResponseMessage> _responses = new();

        public MockHttpClient() : base()
        {
            _baseUrl = new Uri("https://en.wikipedia.org/w/api.php");
        }

        public MockHttpClient(Uri baseUrl) : base()
        {
            _baseUrl = baseUrl;
        }

        public MockHttpClient(string baseUrl, System.Collections.Generic.Dictionary<string, HttpResponseMessage> responses) 
            : this()
        {
            foreach (var kvp in responses)
                _responses[kvp.Key] = kvp.Value;
        }

        /// <summary>
        /// Matches requests against stored mock responses.
        /// </summary>
        public override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, 
            CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();

            // Try exact match first (for ordered multi-call tests)
            if (_responses.TryGetValue(url, out var response))
                return Task.FromResult(response);

            // Try base-path prefix matching: any URL starting with the base path gets passed through
            foreach (var kvp in _responses)
            {
                var pattern = kvp.Key;
                // If stored pattern is just a base path (no query string), match any URL starting with it
                if (!pattern.Contains('?') && url.StartsWith(pattern, StringComparison.Ordinal))
                    return Task.FromResult(kvp.Value);
            }

            // No mock found - return null do not spam a real server with unit test calls
            return Task.FromResult<HttpResponseMessage>(null);
        }
    }
}
