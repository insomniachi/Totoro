using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using HtmlAgilityPack;
using Totoro.Core.Helpers;

namespace Totoro.Core.Services;

/// <summary>A news article: its headline, one-line summary, link and when it was published.</summary>
/// <param name="Category">What it's about, e.g. "Anime", "Manga", "Industry"; "" if the feed doesn't say.</param>
/// <param name="Published">default if the feed's date doesn't parse.</param>
public sealed record NewsArticle(string Title, string Summary, string Category, Uri Url, DateTimeOffset Published);

/// <summary>A piece of an article's body: a paragraph (<see cref="Text"/>), or an image with its caption; a video is its thumbnail, opening <see cref="Video"/>.</summary>
public sealed record ArticleBlock(string Text, string Image, string Caption, Uri? Video);

/// <summary>A news site: its RSS feed, and the host its articles are on.</summary>
public sealed record NewsSource(string Name, string FeedUrl, string Host)
{
	// Names its item in the source picker, for UI Automation.
	public override string ToString() => Name;
}

/// <summary>The latest anime news, from a news site's RSS feed.</summary>
public sealed class NewsService(IHttpClientFactory httpClients)
{
	/// <summary>The sites news can come from; the first is the default.</summary>
	public static IReadOnlyList<NewsSource> Sources { get; } =
	[
		new("Anime News Network", "https://www.animenewsnetwork.com/all/rss.xml", "animenewsnetwork.com"),
		new("MyAnimeList", "https://myanimelist.net/rss/news.xml", "myanimelist.net"),
	];

	/// <summary>The source called <paramref name="name"/>, or null if there's none.</summary>
	public static NewsSource? FindSource(string name) => Sources.FirstOrDefault(x => x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

	/// <summary>The newest articles first.</summary>
	public async Task<IReadOnlyList<NewsArticle>> GetLatestAsync(NewsSource source, CancellationToken ct = default)
	{
		using var http = httpClients.CreateClient();
		string xml;
		try
		{
			xml = await http.GetStringAsync(source.FeedUrl, ct);
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
		{
			throw new InvalidOperationException(NetworkErrors.Describe(ex, $"the news from {source.Name}"), ex);
		}

		try
		{
			return Parse(xml);
		}
		catch (XmlException ex)
		{
			throw new InvalidOperationException($"Couldn't read the news ({ex.Message}).", ex);
		}
	}

	/// <summary>An article's body, from its page, to read in the app.</summary>
	/// <exception cref="ArgumentException">Not an article from the feed.</exception>
	public async Task<IReadOnlyList<ArticleBlock>> GetArticleAsync(Uri url, CancellationToken ct = default)
	{
		if (url.Scheme != Uri.UriSchemeHttps
			|| !Sources.Any(x => url.Host.Equals(x.Host, StringComparison.OrdinalIgnoreCase) || url.Host.EndsWith("." + x.Host, StringComparison.OrdinalIgnoreCase)))
		{
#pragma warning disable CA2208 // The message is shown to the user and the agent; a parameter name would trail it.
			throw new ArgumentException($"Only articles from {string.Join(" and ", Sources.Select(x => x.Name))} can be read in the app.");
#pragma warning restore CA2208
		}

		using var http = httpClients.CreateClient();
		string html;
		try
		{
			html = await http.GetStringAsync(url, ct);
		}
		catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
		{
			throw new InvalidOperationException(NetworkErrors.Describe(ex, "the article"), ex);
		}

		ct.ThrowIfCancellationRequested();
		var blocks = await Task.Run(() => ParseArticle(html, url), ct);
		return blocks.Count > 0 ? blocks : throw new InvalidOperationException("Couldn't find the article's text on its page.");
	}

	/// <summary>The article's paragraphs, images and videos, in order.</summary>
	internal static IReadOnlyList<ArticleBlock> ParseArticle(string html, Uri page)
	{
		var doc = new HtmlDocument();
		doc.LoadHtml(html);
		// Anime News Network keeps its body in div.meat, its reviews and columns in the element with the most paragraphs;
		// MyAnimeList in the news container's div.content.
		var body = doc.DocumentNode.SelectSingleNode("//div[contains(concat(' ', @class, ' '), ' meat ')]")
			?? doc.DocumentNode.SelectSingleNode("//div[contains(concat(' ', @class, ' '), ' news-container ')]//div[contains(concat(' ', @class, ' '), ' content ')]")
			?? doc.DocumentNode.Descendants().Where(x => x.NodeType == HtmlNodeType.Element)
								.Where(x => x.ChildNodes.Any(c => c.Name == "p"))
								.MaxBy(x => x.ChildNodes.Count(c => c.Name == "p"));
		var blocks = new List<ArticleBlock>();
		if (body is not null)
		{
			Walk(body, blocks, page);
		}

		return blocks;
	}

	private static readonly HashSet<string> s_textElements = ["p", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote", "li"];
	private static readonly HashSet<string> s_inlineElements = ["#text", "a", "abbr", "b", "cite", "code", "em", "i", "mark", "s", "small", "span", "strong", "sub", "sup", "time", "u"];

	private static void Walk(HtmlNode node, List<ArticleBlock> blocks, Uri page)
	{
		// Text and inline elements outside a paragraph (MyAnimeList's lines, split by <br>) make up one line.
		var line = new StringBuilder();
		foreach (var child in node.ChildNodes)
		{
			if (child.Name is "script" or "style" or "noscript" or "#comment")
			{
				continue;
			}

			if (s_inlineElements.Contains(child.Name) && !child.Descendants().Any(x => x.Name is "img" or "iframe" or "figure" or "br" || s_textElements.Contains(x.Name)))
			{
				line.Append(child.OuterHtml);
				continue;
			}

			AddText(line.ToString(), "", blocks);
			line.Clear();
			switch (child.Name)
			{
				case "br":
					break;
				case "figure":
					if (Image(child.Descendants("img").FirstOrDefault(), page) is { } figure)
					{
						var caption = child.Descendants("figcaption").FirstOrDefault(x => !x.HasClass("copyright"));
						blocks.Add(new ArticleBlock("", figure, Text(caption?.InnerHtml), null));
					}

					break;
				case "img":
					if (Image(child, page) is { } image)
					{
						blocks.Add(new ArticleBlock("", image, "", null));
					}

					break;
				case "iframe":
					// YouTube embeds become their thumbnail, opening the video.
					var match = Regex.Match(child.GetAttributeValue("src", ""), @"youtube(?:-nocookie)?\.com/embed/([\w-]+)");
					if (match.Success)
					{
						var id = match.Groups[1].Value;
						blocks.Add(new ArticleBlock("", $"https://img.youtube.com/vi/{id}/hqdefault.jpg", "", new Uri($"https://www.youtube.com/watch?v={id}")));
					}

					break;
				default:
					// A paragraph with an image or video in it is walked like any other element, so they come out in order.
					if (s_textElements.Contains(child.Name) && !child.Descendants().Any(x => x.Name is "img" or "iframe" or "figure"))
					{
						AddText(child.InnerHtml, child.Name == "li" ? "• " : "", blocks);
					}
					else
					{
						Walk(child, blocks, page);
					}

					break;
			}
		}

		AddText(line.ToString(), "", blocks);
	}

	private static void AddText(string html, string prefix, List<ArticleBlock> blocks)
	{
		var text = Regex.Replace(Text(html), @"\s+", " ");
		if (text.Length > 0)
		{
			blocks.Add(new ArticleBlock(prefix + text, "", "", null));
		}
	}

	// "//cdn…" and "/…" sources are made absolute against the page; only https ones are downloaded.
	private static string? Image(HtmlNode? img, Uri page)
	{
		var src = img?.GetAttributeValue("data-src", null) ?? img?.GetAttributeValue("src", null);
		return !string.IsNullOrEmpty(src) && Uri.TryCreate(page, src, out var url) && url.Scheme == Uri.UriSchemeHttps ? url.ToString() : null;
	}

	internal static IReadOnlyList<NewsArticle> Parse(string xml)
	{
		var articles = new List<NewsArticle>();
		foreach (var item in XDocument.Parse(xml).Descendants("item"))
		{
			if (!Uri.TryCreate((string?)item.Element("link"), UriKind.Absolute, out var url))
			{
				continue;
			}

			DateTimeOffset.TryParse((string?)item.Element("pubDate"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var published);
			articles.Add(new NewsArticle(
				Text((string?)item.Element("title")),
				Text((string?)item.Element("description")),
				Text((string?)item.Element("category")),
				url,
				published));
		}

		return [.. articles.OrderByDescending(x => x.Published)];
	}

	// Summaries can hold markup (<cite>) and entities.
	private static string Text(string? html)
	{
		if (string.IsNullOrWhiteSpace(html))
		{
			return "";
		}

		var doc = new HtmlDocument();
		doc.LoadHtml(html);
		return HtmlEntity.DeEntitize(doc.DocumentNode.InnerText).Trim();
	}
}
