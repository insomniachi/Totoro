using CommunityToolkit.Mvvm.Messaging;

namespace Totoro.Core.Settings;

/// <summary>Sent when News is shown in or hidden from the menu, so the menu follows straight away.</summary>
public sealed record ShowNewsChangedMessage(bool Show);

/// <summary>Sent when the news source changes, so the News page follows straight away.</summary>
public sealed record NewsSourceChangedMessage(string Source);

public static class NewsPreferences
{
	/// <summary>The News page's key in the menu (its label).</summary>
	public const string PageKey = "News";

	private const string ShowNewsKey = "ShowNews";
	private const string NewsSourceKey = "NewsSource";

	extension(IPreferences preferences)
	{
		/// <summary>Whether the menu has News; on by default, for users who don't care for news to turn off.</summary>
		public bool ShowNews
		{
			get => preferences.ReadKey(ShowNewsKey, true);
			set
			{
				preferences.SaveKey(ShowNewsKey, value);
				WeakReferenceMessenger.Default.Send(new ShowNewsChangedMessage(value));
			}
		}

		/// <summary>The name of the site the News page shows, one of <see cref="Services.NewsService.Sources"/>.</summary>
		public string NewsSource
		{
			get => preferences.ReadKey(NewsSourceKey, "") is { Length: > 0 } source ? source : Services.NewsService.Sources[0].Name;
			set
			{
				preferences.SaveKey(NewsSourceKey, value);
				WeakReferenceMessenger.Default.Send(new NewsSourceChangedMessage(value));
			}
		}
	}
}
