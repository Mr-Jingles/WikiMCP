namespace WikiMCPServer.Models;

/// <summary>
/// Represents a result from a Wikipedia lookup.
/// </summary>
public class WikiLookupResult
{
    /// <summary>
    /// The title of the article (may be trimmed if the input had spaces).
    /// </summary>
    public string Title { get; set; } = "";

    /// <summary>
    /// The URL slug of the page.
    /// </summary>
    public string Slug { get; set; } = "";

    /// <summary>
    /// The extracted summary text from the Wikipedia page, or empty if no extract is available.
    /// </summary>
    public string Extract { get; set; } = "";
}
