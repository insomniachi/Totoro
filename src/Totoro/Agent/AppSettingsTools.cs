using System.ComponentModel;
using Totoro.Core.Agent;
using Totoro.Core.Modules;
using Totoro.Core.Modules.Anime;
using Totoro.Core.Modules.Media;
using Totoro.Core.Modules.Streaming;
using Totoro.Core.Navigation;
using Totoro.Core.Services;
using Totoro.Core.Settings;
using Totoro.Modules.AnimeProviders.Downloads;

namespace Totoro.Agent;

[Description("The app's settings.")]
public sealed record AppSettings(
	AppTheme Theme,
	AppBackdrop Backdrop,
	[property: Description("Where the user's list and anime information come from; one of animeDatabases.")]
	string AnimeDatabase,
	IReadOnlyList<string> AnimeDatabases,
	[property: Description("Whether changes to the user's list (in the anime database) are made on their other lists too: the other databases they're signed in to.")]
	bool SyncOtherLists,
	[property: Description("Where episodes are found (unless an anime has its own); one of animeProviders. \"Downloads\" plays downloaded episodes; providers to stream from come as plugins (install_plugin).")]
	string AnimeProvider,
	IReadOnlyList<string> AnimeProviders,
	[property: Description("Where episodes play; one of mediaPlayers. The built-in player offers skipping and the next episode over the video, and can be controlled with the playback tools.")]
	string MediaPlayer,
	IReadOnlyList<string> MediaPlayers,
	[property: Description("What happens when an opening starts: Off (nothing), Ask (offer to skip) or Automatic (skip it).")]
	SkipMode OpeningSkipMode,
	SkipMode EndingSkipMode,
	[property: Description("Whether the next episode plays by itself when one is finished.")]
	bool PlayNextAutomatically,
	[property: Description("Whether the next episode (to watch, or offered after one) skips filler episodes; a filler asked for by number still plays.")]
	bool SkipFillers,
	[property: Description("Whether the episode playing shows as the user's activity on Discord.")]
	bool ShowOnDiscord,
	[property: Description("The page the app opens on; one of startupPages.")]
	string StartupPage,
	IReadOnlyList<string> StartupPages,
	[property: Description("Whether the app opens on anime or manga (its Anime | Manga switch).")]
	MediaMode StartupMode,
	[property: Description("Where episodes are downloaded to, a folder for each anime named with its title.")]
	string DownloadFolder,
	[property: Description("yt-dlp.exe, which downloads HLS streams; empty when it's found on the PATH.")]
	string YtDlpPath,
	[property: Description("Whether the user gets a Windows notification when the next episode of an anime they're watching is out (while the app's open).")]
	bool NotifyNewEpisodes,
	[property: Description("Whether the menu has the News page (anime and manga headlines).")]
	bool ShowNews,
	[property: Description("The site the News page's headlines come from: Anime News Network or MyAnimeList.")]
	string NewsSource,
	[property: Description("Whether the app's own players (the built-in player, mpv playing in the app) play in Totoro's main window, covering it while they play, so sharing that one window (e.g. on Discord) shows the episode; false opens a window of their own. Applies to the next player opened.")]
	bool PlayInMainWindow);

[Description("A module (an anime database, provider, media player...) and its settings.")]
public sealed record ModuleSettingsInfo(string Module, IReadOnlyList<ModuleSettingInfo> Settings);

[Description("A setting of a module.")]
public sealed record ModuleSettingInfo(
	[property: Description("What update_module_setting takes.")]
	string Name,
	string DisplayName,
	string? Description,
	string Value,
	[property: Description("The values it can have, if it's a choice.")]
	IReadOnlyList<string>? AllowedValues);

[Description("An online account (e.g. AniList) the user can sign in to.")]
public sealed record AccountInfo(string Service, bool IsSignedIn, string? UserName);

/// <summary>Agent tools for the app's settings, its modules' settings and the user's accounts.</summary>
public sealed class AppSettingsTools(
	IPreferences preferences,
	IAppearanceService appearance,
	IFactory<IAnimeTracker> trackers,
	IFactory<IAnimeProvider> providers,
	IFactory<IMediaPlayer> players,
	IEnumerable<Descriptor> modules,
	IEnumerable<IModuleSettings> moduleSettings,
	IEnumerable<NavigationItemViewModel> pages,
	IEnumerable<IAccount> accounts,
	Playback.DownloadNotifier notifier)
{
	[AgentTool("get_app_settings")]
	[Description("The app's settings: theme, anime database (and keeping other lists in sync), anime provider, media player, skipping, playing the next episode, showing it on Discord, what anime cards show, startup page and mode (anime or manga), download folder, new-episode notifications, showing News in the menu and its source.")]
	public AppSettings GetAppSettings()
	{
		var databases = trackers.CreateAll().ToList();
		var selected = databases.FirstOrDefault(x => x.Id == preferences.SelectedAnimeDatabase) ?? databases.FirstOrDefault();
		var startupPages = pages.Where(x => !x.IsFooter).ToList();
		var animeProviders = GetAnimeProviders();
		var animeProvider = animeProviders.FirstOrDefault(x => x.Id == preferences.SelectedAnimeProvider) ?? animeProviders.FirstOrDefault();
		var mediaPlayers = GetMediaPlayers();
		var mediaPlayer = mediaPlayers.FirstOrDefault(x => x.Id == preferences.SelectedMediaPlayer) ?? mediaPlayers.FirstOrDefault();
		return new AppSettings(
			appearance.Theme,
			appearance.Backdrop,
			selected?.Name ?? "",
			[.. databases.Select(x => x.Name)],
			preferences.SyncOtherLists,
			animeProvider?.Name ?? "",
			[.. animeProviders.Select(x => x.Name)],
			mediaPlayer?.Name ?? "",
			[.. mediaPlayers.Select(x => x.Name)],
			preferences.OpeningSkipMode,
			preferences.EndingSkipMode,
			preferences.PlayNextAutomatically,
			preferences.SkipFillers,
			preferences.ShowOnDiscord,
			preferences.FindStartupItem(startupPages)?.Name ?? "",
			[.. startupPages.Select(x => x.Name)],
			preferences.StartupMode,
			preferences.DownloadFolder,
			preferences.YtDlpPath,
			preferences.NotifyNewEpisodes,
			preferences.ShowNews,
			preferences.NewsSource,
			preferences.PlayInMainWindow);
	}

	[AgentTool("update_app_settings")]
	[Description("Changes the app's settings. Only the values given change; theme and backdrop apply straight away. Returns the settings as they are now.")]
	public AppSettings UpdateAppSettings(
		AppTheme? theme = null,
		AppBackdrop? backdrop = null,
		[Description("One of animeDatabases from get_app_settings.")] string? animeDatabase = null,
		[Description("Whether changes to the user's list are made on their other lists too.")] bool? syncOtherLists = null,
		[Description("One of animeProviders from get_app_settings.")] string? animeProvider = null,
		[Description("One of mediaPlayers from get_app_settings.")] string? mediaPlayer = null,
		SkipMode? openingSkipMode = null,
		SkipMode? endingSkipMode = null,
		bool? playNextAutomatically = null,
		[Description("Whether the next episode skips filler episodes.")] bool? skipFillers = null,
		[Description("Whether the episode playing shows as the user's activity on Discord.")] bool? showOnDiscord = null,
		[Description("One of startupPages from get_app_settings.")] string? startupPage = null,
		[Description("Whether the app opens on anime or manga.")] MediaMode? startupMode = null,
		[Description("A folder to download episodes to; empty for the default (Videos\\Totoro).")] string? downloadFolder = null,
		[Description("The path of yt-dlp.exe, which downloads HLS streams; empty to find it on the PATH.")] string? ytDlpPath = null,
		[Description("Whether the user's notified when a new episode of an anime they're watching is out.")] bool? notifyNewEpisodes = null,
		[Description("Whether the menu has the News page; it shows or hides straight away.")] bool? showNews = null,
		[Description("The site the News page's headlines come from: Anime News Network or MyAnimeList.")] string? newsSource = null,
		[Description("true plays episodes in Totoro's main window (the default; sharing that window shows them), false in a window of their own; applies to the next player opened.")] bool? playInMainWindow = null)
	{
		if (animeDatabase is not null)
		{
			var databases = trackers.CreateAll().ToList();
			preferences.SelectedAnimeDatabase = databases.FirstOrDefault(x => x.Name.Equals(animeDatabase, StringComparison.OrdinalIgnoreCase))?.Id
				?? throw new AgentToolException($"There's no anime database called {animeDatabase}; they're {string.Join(", ", databases.Select(x => x.Name))}.");
		}

		if (animeProvider is not null)
		{
			var animeProviders = GetAnimeProviders();
			if (animeProviders.Count == 0)
			{
				throw new AgentToolException("No anime provider is installed: they come as plugins. Use list_plugins and install_plugin to get one.");
			}

			preferences.SelectedAnimeProvider = animeProviders.FirstOrDefault(x => x.Name.Equals(animeProvider, StringComparison.OrdinalIgnoreCase))?.Id
				?? throw new AgentToolException($"There's no anime provider called {animeProvider}; they're {string.Join(", ", animeProviders.Select(x => x.Name))}.");
		}

		if (mediaPlayer is not null)
		{
			var mediaPlayers = GetMediaPlayers();
			preferences.SelectedMediaPlayer = mediaPlayers.FirstOrDefault(x => x.Name.Equals(mediaPlayer, StringComparison.OrdinalIgnoreCase))?.Id
				?? throw new AgentToolException($"There's no media player called {mediaPlayer}; they're {string.Join(", ", mediaPlayers.Select(x => x.Name))}.");
		}

		if (startupPage is not null)
		{
			var page = pages.Where(x => !x.IsFooter).FirstOrDefault(x => x.Name.Equals(startupPage, StringComparison.OrdinalIgnoreCase))
				?? throw new AgentToolException($"There's no page called {startupPage}.");
			preferences.StartupPage = page.Key;
		}

		if (startupMode is { } mode)
		{
			preferences.StartupMode = mode;
		}

		if (theme is { } newTheme)
		{
			appearance.Theme = newTheme;
		}

		if (backdrop is { } newBackdrop)
		{
			appearance.Backdrop = newBackdrop;
		}

		if (openingSkipMode is { } opening)
		{
			preferences.OpeningSkipMode = opening;
		}

		if (endingSkipMode is { } ending)
		{
			preferences.EndingSkipMode = ending;
		}

		if (syncOtherLists is { } sync)
		{
			preferences.SyncOtherLists = sync;
		}

		if (playNextAutomatically is { } playNext)
		{
			preferences.PlayNextAutomatically = playNext;
		}

		if (skipFillers is { } skip)
		{
			preferences.SkipFillers = skip;
		}

		if (showOnDiscord is { } discord)
		{
			preferences.ShowOnDiscord = discord;
		}

		if (downloadFolder is not null)
		{
			preferences.DownloadFolder = downloadFolder.Trim();
		}

		if (ytDlpPath is not null)
		{
			ytDlpPath = ytDlpPath.Trim().Trim('"');
			if (ytDlpPath.Length > 0 && !File.Exists(ytDlpPath))
			{
				throw new AgentToolException($"There's no file at {ytDlpPath}.");
			}

			preferences.YtDlpPath = ytDlpPath;
		}

		if (notifyNewEpisodes is { } notifyNew)
		{
			preferences.NotifyNewEpisodes = notifyNew;
		}

		if (showNews is { } news)
		{
			preferences.ShowNews = news;
		}

		if (newsSource is not null)
		{
			preferences.NewsSource = NewsService.FindSource(newsSource)?.Name
				?? throw new AgentToolException($"There's no news source called {newsSource}; they're {string.Join(", ", NewsService.Sources.Select(x => x.Name))}.");
		}

		if (playInMainWindow is { } inMainWindow)
		{
			preferences.PlayInMainWindow = inMainWindow;
		}

		return GetAppSettings();
	}

	[AgentTool("send_test_notification")]
	[Description("Shows a Windows notification like a new episode's, for the user to check that they get them.")]
	public async Task<string> SendTestNotification() =>
		await notifier.NotifyTestAsync() ? "Sent." : throw new AgentToolException("Windows didn't take it: notifications may be turned off for Totoro in Windows' settings.");

	[AgentTool("get_module_settings")]
	[Description("The settings of the app's modules: anime databases, anime providers, media players, torrent streaming... \"Player\" holds what every player shares: keyboard shortcuts, audio and subtitle languages, volume, starting full screen.")]
	public IReadOnlyList<ModuleSettingsInfo> GetModuleSettings([Description("Only this module's.")] string? module = null)
	{
		return
		[
			.. moduleSettings.Where(x => module is null || x.Descriptor.Name.Equals(module, StringComparison.OrdinalIgnoreCase))
							 .Select(x => new ModuleSettingsInfo(x.Descriptor.Name, [.. Editable(x.Config).Select(Describe)]))
							 .Where(x => x.Settings.Count > 0)
		];
	}

	[AgentTool("update_module_setting")]
	[Description("Changes a setting of a module (from get_module_settings).")]
	public ModuleSettingsInfo UpdateModuleSetting(
		string module,
		[Description("The setting's name.")] string setting,
		[Description("Its new value, written as get_module_settings shows it: true or false, a number, one of its allowedValues, a date (yyyy-MM-dd), a time (HH:mm), a duration (h:mm:ss), a color (#RRGGBB), a list (items separated by commas), or text.")] string value)
	{
		var settings = moduleSettings.FirstOrDefault(x => x.Descriptor.Name.Equals(module, StringComparison.OrdinalIgnoreCase))
			?? throw new AgentToolException($"There's no module called {module}.");
		// Through the settings page's view of them, so the agent is held to the same rules: no hidden settings, ranges, choices.
		var options = Editable(settings.Config).ToList();
		var option = options.FirstOrDefault(x => x.Name.Equals(setting, StringComparison.OrdinalIgnoreCase))
			?? options.FirstOrDefault(x => x.DisplayName?.Equals(setting, StringComparison.OrdinalIgnoreCase) == true);
		if (option is null)
		{
			throw new AgentToolException($"{settings.Descriptor.Name} has no setting called {setting}.");
		}

		// Bound to the settings: checked (type, choices, range) and written as the settings page would.
		if (!option.TrySetValue(value, out var error))
		{
			throw new AgentToolException(error ?? $"\"{value}\" isn't a valid value for {setting}.");
		}

		settings.Save();
		return new ModuleSettingsInfo(settings.Descriptor.Name, [.. Editable(settings.Config).Select(Describe)]);
	}

	[AgentTool("get_accounts")]
	[Description("The online accounts the user can sign in to, and whether they are.")]
	public async Task<IReadOnlyList<AccountInfo>> GetAccountsAsync()
	{
		List<AccountInfo> result = [];
		foreach (var account in accounts)
		{
			var user = account.IsSignedIn ? await account.GetUserAsync() : null;
			result.Add(new AccountInfo(account.Name, account.IsSignedIn, user?.Name));
		}

		return result;
	}

	[AgentTool("sign_in")]
	[Description("Starts signing in to an account; the user finishes it in the window that opens.")]
	public async Task<string> SignInAsync(string service)
	{
		var account = FindAccount(service);
		return await account.SignInAsync() ? $"Signed in to {account.Name}." : $"Didn't sign in to {account.Name}.";
	}

	[AgentTool("sign_out", RequiresApproval = true)]
	[Description("Signs out of an account.")]
	public async Task<string> SignOutAsync(string service)
	{
		var account = FindAccount(service);
		await account.SignOutAsync();
		return $"Signed out of {account.Name}.";
	}

	/// <summary>The media players, named as their modules are.</summary>
	private List<NamedModule> GetAnimeProviders()
	{
		// Not Downloads: what's downloaded is played first, whatever the provider.
		return [.. providers.CreateAll().DistinctBy(x => x.Id).Where(x => x.Id != DownloadsModule.Id).Select(x => new NamedModule(x.Id, x.Name))];
	}

	private List<NamedModule> GetMediaPlayers()
	{
		return [.. players.CreateAll().Select(x => new NamedModule(x.Id, modules.FirstOrDefault(m => m.Id == x.Id)?.Name ?? x.Name))];
	}

	private sealed record NamedModule(Guid Id, string Name);

	private IAccount FindAccount(string service)
	{
		return accounts.FirstOrDefault(x => x.Name.Equals(service, StringComparison.OrdinalIgnoreCase))
			?? throw new AgentToolException($"There's no account for {service}; they're {string.Join(", ", accounts.Select(x => x.Name))}.");
	}

	/// <summary>The settings that hold a value: not the buttons for actions, which have agent tools of their own.</summary>
	private static IEnumerable<DataContainerProperty> Editable(DataContainerConfig config) =>
		config.ToDataContainer().Where(x => x.EditorType != DataContainerEditors.Button);

	private static ModuleSettingInfo Describe(DataContainerProperty property)
	{
		return new ModuleSettingInfo(
			property.Name,
			property.DisplayName ?? property.Name,
			// The settings page shows shortcuts as keycaps; the agent needs to know how they're written.
			property.EditorType == DataContainerEditors.Shortcut
				? $"{property.Description} Shortcuts separated by commas, each a key's name (VirtualKey's) after any of Ctrl, Shift, Alt and Win held with it, e.g. Space, Ctrl+Right, Shift+N, F11, Number1.".Trim()
				: property.Description,
			// Secrets stay out of the chat: the model is only told whether one is set.
			property.EditorType == DataContainerEditors.Password
				? property.Value is string { Length: > 0 } ? "(set)" : ""
				: SettingText.Format(property.Value),
			property.AllowedValues?.Any() == true ? [.. property.AllowedValues.Select(x => x.ToString() ?? "")] : null);
	}
}
