// This MCP server will allow an AI agent to quickly query wikipedia for answers

using System.ComponentModel;
using System.Text.Json;
using WikiMCPServer.Models;
using ModelContextProtocol.Server;

namespace WikiMCP.Services.Commands
{
    /// <summary>
    /// The command for the Wikipedia lookup tool.
    /// </summary>
    public class LookUpCommand
    {
        private const string BaseUrl = "https://en.wikipedia.org/w/api.php";
        private static readonly HttpClient DefaultHttpClient;

        static LookUpCommand()
        {
            DefaultHttpClient = new HttpClient();
        }

        private readonly HttpClient _httpClient;

        /// <summary>
        /// Creates a new LookUpCommand with the default HttpClient.
        /// </summary>
        public LookUpCommand() : this(DefaultHttpClient)
        {
        }

        /// <summary>
        /// Creates a new LookUpCommand with a specific HttpClient (for testing).
        /// </summary>
        public LookUpCommand(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        /// <summary>
        /// Executes the lookup and returns the Wikipedia summary.
        /// </summary>
        [McpServerTool, Description("Look up a term or concept on Wikipedia and return its summary. Use this when you need to find information about people, places, events, concepts, or any topic from Wikipedia.")]
        public async Task<WikiLookupResult?> Execute([Description("The name, title, or slug of the topic to search for on Wikipedia")] string title)
        {
            return await LookupAsync(title, "title");
        }

        private async Task<WikiLookupResult?> LookupAsync(string query, string lookupType)
        {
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
                        // No page found with exact title — trim and try slug-based lookup as fallback
                        return await LookupAsync(query.Trim(), "slug");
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
