using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;
using ModelContextProtocol.Server;
using WikiMCPServer.Models;

namespace WikiMCPServer.Services
{
    /// <summary>
    /// A service that allows querying Wikipedia via the MCP protocol.
    /// </summary>
    public class WikiLookupService
    {
        private readonly HttpClient _httpClient;
        private readonly IMemoryCache _cache;
        private const string BaseUrl = "https://en.wikipedia.org/w/api.php";

        public WikiLookupService(HttpClient httpClient, IMemoryCache cache)
        {
            _httpClient = httpClient;
            _cache = cache;
        }

        /// <summary>
        /// Looks up a term on Wikipedia using the title.
        /// </summary>
        /// <param name="title">The Wikipedia article title to look up.</param>
        /// <returns>A WikiLookupResult containing the article information.</returns>
        public async Task<WikiLookupResult?> LookUp(string title)
        {
            return await LookupAsync(title, "title");
        }

        [McpServerTool, Description("Lookup using wikipedia service.")]
        private async Task<WikiLookupResult?> LookupAsync([Description("query to pass to wikipedia")] string query,  [Description("if you are looking for a title or article")] string lookupType)
        {
            // Try cache first
            var cachedKey = $"wiki_{lookupType}_{query}";
            if (_cache.TryGetValue(cachedKey, out WikiLookupResult? cachedResult))
            {
                return cachedResult!;
            }

            var url = BaseUrl + $"?action=query&format=json&origin=0&prop=extracts|pageimages&titles={EscapeWikipediaTitle(query)}";

            try
            {
                using var response = await _httpClient.GetAsync(url);
                response.EnsureSuccessStatusCode();

                using var stream = await response.Content.ReadAsStreamAsync();
                var jsonDocument = JsonDocument.Parse(stream);
                var rootElement = jsonDocument.RootElement;

                // Extract the page data
                if (rootElement.TryGetProperty("query", out var queryElement))
                {
                    if (!queryElement.TryGetProperty("pages", out var pagesElement) ||
                        !pagesElement.EnumerateObject().Any())
                    {
                        throw new ArgumentException($"No results found for '{query}' on Wikipedia.");
                    }

                    // Get the first (and typically only) page
                    var pageElement = pagesElement.EnumerateObject().First();

                    // Extract the title from the page data
                    string pageTitle;
                    if (pageElement.Value.TryGetProperty("title", out var titleProp))
                    {
                        if (titleProp.ValueKind == JsonValueKind.String)
                            pageTitle = titleProp.GetString() ?? "";
                        else
                            pageTitle = titleProp.GetRawText();
                    }
                    else
                    {
                        pageTitle = query.Trim();
                    }

                    // Extract the slug from the page data
                    string slug;
                    if (pageElement.Value.TryGetProperty("slug", out var slugProp))
                    {
                        if (slugProp.ValueKind == JsonValueKind.String)
                            slug = slugProp.GetString() ?? "";
                        else
                            slug = slugProp.GetRawText();
                    }
                    else if (pageElement.Value.TryGetProperty("pageid", out var pageIdProp))
                    {
                        if (pageIdProp.ValueKind == JsonValueKind.Number)
                            slug = $"wiki-{pageIdProp.GetInt32()}";
                        else
                            slug = pageIdProp.GetRawText();
                    }
                    else
                    {
                        // Fallback: convert title to slug format
                        slug = pageTitle.ToLowerInvariant().Replace(" ", "-");
                    }

                    // Extract the extract field
                    if (!pageElement.Value.TryGetProperty("extract", out var extractProp))
                    {
                        return new WikiLookupResult
                        {
                            Title = pageTitle,
                            Slug = slug,
                            Extract = ""
                        };
                    }

                    string result;
                    if (extractProp.ValueKind == JsonValueKind.String)
                    {
                        result = extractProp.GetString() ?? "";
                    }
                    else
                    {
                        result = extractProp.GetRawText();
                    }

                    // Cache the result
                    _cache.Set(cachedKey, new WikiLookupResult
                    {
                        Title = pageTitle,
                        Slug = slug,
                        Extract = result
                    }, TimeSpan.FromMinutes(15));

                    return new WikiLookupResult
                    {
                        Title = pageTitle,
                        Slug = slug,
                        Extract = result
                    };
                }
                else
                {
                    throw new InvalidOperationException("Failed to parse Wikipedia response.");
                }
            }
            catch (HttpRequestException ex)
            {
                var message = $"HTTP error while querying Wikipedia: {ex.Message}";
                if (lookupType == "title")
                {
                    // For title-based lookups, also try URL slug lookup as a fallback
                    return await LookupAsync(query, "slug");
                }

                throw new InvalidOperationException(message);
            }
        }

        private static string EscapeWikipediaTitle(string title)
        {
            return Uri.EscapeDataString(title.Replace(" ", "%20"));
        }
    }
}
