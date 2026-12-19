using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using OnboardingKit;
using QuizBuilder.App.Onboarding;
using QuizBuilder.App.Services;
using QuizBuilder.App.Theming;
using QuizBuilder.App.ViewModels;
using QuizBuilder.App.Views;
using QuizBuilder.Core;
using QuizBuilder.Core.Interfaces;
using QuizBuilder.Core.Theming;

namespace QuizBuilder.App;

public partial class App : Application
{
    private ServiceProvider? _services;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // A startup exception used to kill the app silently — no window, nothing
        // in the event log — because there was no global handler. These write the
        // full exception to crash.log beside the exe and show it, so a failure is
        // never again a black box. Registered first, before any service is built.
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            LogCrash(args.ExceptionObject as Exception, "AppDomain.UnhandledException");

        DispatcherUnhandledException += (_, args) =>
        {
            LogCrash(args.Exception, "DispatcherUnhandledException");
            // Leave Handled=false: the app is in an unknown state, so still exit,
            // but now with a log and a message the user can report.
        };

        var services = new ServiceCollection();

        // Core: settings, document, .qbx, token protection, navigation.
        // Passing null puts settings.json beside the .exe (portable).
        services.AddQuizBuilderCore();

        // Shell.
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<ShellWindow>();

        // Desktop glue for Core's crash-recovery service (snapshot while dirty,
        // clear on clean save/exit, restore prompt at startup).
        services.AddSingleton<CrashRecoveryCoordinator>();

        // Tabs. Each View and its ViewModel are singletons so a tab keeps its
        // state across navigation; transient registration would rebuild the
        // tab (and lose scroll position and unsaved input) on every switch.
        services.AddSingleton<HelpViewModel>();
        services.AddSingleton<HelpView>();

        services.AddSingleton<ThemeViewModel>();
        services.AddSingleton<ThemeView>();

        services.AddSingleton<SettingsViewModel>();
        services.AddSingleton<SettingsView>();

        services.AddSingleton<QuizBuilderViewModel>();
        services.AddSingleton<QuizBuilderView>();

        services.AddSingleton<PreviewViewModel>();
        services.AddSingleton<PreviewView>();

        services.AddSingleton<PublishViewModel>();
        services.AddSingleton<GitHubViewModel>();
        services.AddSingleton<TakeViewModel>();
        services.AddSingleton<AnalyticsViewModel>();
        services.AddSingleton<FlashCardsViewModel>();
        services.AddSingleton<StudyCardsViewModel>();
        services.AddSingleton<ReviewViewModel>();
        services.AddSingleton<QuestionBankViewModel>();
        services.AddSingleton<PublishView>();
        services.AddSingleton<GitHubView>();
        services.AddSingleton<TakeView>();
        services.AddSingleton<AnalyticsView>();
        services.AddSingleton<FlashCardsView>();
        services.AddSingleton<StudyCardsView>();
        services.AddSingleton<ReviewView>();
        services.AddSingleton<QuestionBankView>();

        // Offline spell-check (feature B). Dictionary is a singleton: loading
        // the embedded en_US word list is not free, and one instance serves
        // every review. The ignore-list store and provider are cheap but kept
        // as singletons for consistency and so a future settings screen shares
        // one store with the review panel.
        services.AddSingleton<ISpellDictionary, HunspellDictionary>();
        services.AddSingleton<SpellIgnoreListStore>();
        // Add-on dictionary packs (Legal, Math, …): the offline provider composes
        // the enabled packs over the Hunspell base per review.
        services.AddSingleton<DictionaryPackStore>();
        services.AddSingleton<ITextReviewProvider, OfflineSpellProvider>();
        services.AddSingleton<SpellFixApplier>();

        // AI grammar review. The app depends on a single IGrammarReviewProvider
        // (the dispatcher), which reads the active AiProvider from settings at
        // call time and forwards to the local-endpoint or Claude transport. Both
        // concrete providers read their config (endpoint/model, or key/model)
        // from settings via closures, so a settings change needs no rebuild.
        services.AddSingleton<IGrammarReviewProvider>(sp =>
        {
            var settings = sp.GetRequiredService<ISettingsService>();

            var local = new LocalEndpointReviewProvider(
                () => (settings.Current.AiReview.LocalEndpointUrl, settings.Current.AiReview.Model));

            var claude = new ClaudeReviewProvider(
                () => (settings.GetAiReviewKey(), settings.Current.AiReview.Model));

            var grammarBot = new GrammarBotReviewProvider(
                () => settings.GetAiReviewKey());

            // Custom = the same OpenAI-style transport as local, but a remote
            // endpoint authenticated with the saved AI-review key as a bearer
            // token. Reuses LocalEndpointReviewProvider with a key getter + label.
            var custom = new LocalEndpointReviewProvider(
                () => (settings.Current.AiReview.CustomEndpointUrl, settings.Current.AiReview.Model),
                http: null,
                apiKey: () => settings.GetAiReviewKey(),
                displayName: "Custom");

            return new DispatchingGrammarProvider(settings, local, claude, grammarBot, custom);
        });

        _services = services.BuildServiceProvider();

        // Settings must load before the theme: the active theme id lives in
        // settings.json.
        var settings = _services.GetRequiredService<ISettingsService>();
        settings.Load();

        // Editor auto-replace / symbol palette read the live editor settings
        // through this static hook (an attached property set in XAML can't take a
        // constructor dependency). Set after Load so the first field is assisted.
        Controls.EditorTextAssist.SettingsProvider = () => settings.Current.Editor;

        // Attempt history, same portable rule: a file beside the exe. Loaded
        // here so the Take tab can show a quiz's history the moment it opens
        // rather than hitting the disk on first paint.
        _services.GetRequiredService<IAttemptHistoryService>().Load();
        _services.GetRequiredService<IPausedAttemptService>().Load();
        _services.GetRequiredService<IQuestionBankService>().Load();

        // ThemeService reads settings in its constructor, so it must be
        // resolved after Load(). Subscribing here rather than inside the
        // service keeps Core free of any WPF reference.
        var themes = _services.GetRequiredService<IThemeService>();
        themes.ThemeChanged += (_, e) => ApplyTheme(e.Tokens);

        ApplyTheme(themes.Current);

        // Start the autosave timer from the restored settings.
        _services.GetRequiredService<IAutoSaveService>().Reconfigure();

        // Onboarding: wire the kit to our settings and navigation. The store
        // reads/writes the two flags on the live AppSettings and saves through
        // SettingsService, so the kit never references Core directly. The tab
        // selector maps a tour step's integer TabIndex (a NavDestination value)
        // back to a navigation call. Done after settings load so the flags are
        // real; the first-run auto-start itself is scheduled in ShellWindow once
        // the window has drawn.
        var navigation = _services.GetRequiredService<INavigationService>();
        var onboardingStore = new DelegateOnboardingStore(
            () => settings.Current.Onboarding.ShowOnboardingHelpers,
            v => settings.Current.Onboarding.ShowOnboardingHelpers = v,
            () => settings.Current.Onboarding.HasSeenTour,
            v => settings.Current.Onboarding.HasSeenTour = v,
            () => settings.Save());
        OnboardingController.Current.Initialize(
            onboardingStore,
            OnboardingContent.TourSteps,
            OnboardingContent.LegendItems,
            selectTab: i => navigation.NavigateTo((NavDestination)i));

        _services.GetRequiredService<ShellWindow>().Show();

        // Crash recovery. Check for a snapshot left by a previous session that
        // did not close cleanly, and offer to restore it — after the window is
        // shown so the prompt has an owner. Then start watching the document so
        // new edits (including a just-restored one) are snapshotted. Order
        // matters: the prompt runs before Start(), and Start() re-captures if
        // the restore left the document dirty, keeping a crash-after-restore
        // covered.
        var crashRecovery = _services.GetRequiredService<CrashRecoveryCoordinator>();
        crashRecovery.CheckForRecovery();
        crashRecovery.Start();
    }

    /// <summary>
    /// Swaps the merged theme dictionary. Called at startup and on every
    /// ThemeChanged, which is what makes the Theme tab update live.
    /// </summary>
    public void ApplyTheme(ThemeTokens tokens)
    {
        var dictionary = ThemeResourceBuilder.Build(tokens);

        // Replace rather than append: merging repeatedly leaves stale
        // dictionaries in the chain, and lookup keeps finding the first match
        // rather than the newest.
        Resources.MergedDictionaries.Clear();
        Resources.MergedDictionaries.Add(dictionary);
    }

    /// <summary>
    /// Writes an unhandled exception to crash.log beside the exe and shows it.
    /// Best-effort and self-contained: it must never throw from inside a crash
    /// handler. System.IO is fully qualified per house style (the WPF markup
    /// temp project drops the implicit using).
    /// </summary>
    private static void LogCrash(Exception? ex, string source)
    {
        try
        {
            var path = System.IO.Path.Combine(AppContext.BaseDirectory, "crash.log");
            var text =
                $"=== {DateTimeOffset.Now:u} ({source}) ==={Environment.NewLine}" +
                (ex?.ToString() ?? "(no exception object)") +
                Environment.NewLine + Environment.NewLine;

            System.IO.File.AppendAllText(path, text);

            MessageBox.Show(
                "Quiz Builder hit an unexpected error while starting and has to close.\n\n" +
                $"Details were saved to:\n{path}\n\n" +
                (ex?.Message ?? "Unknown error"),
                "Quiz Builder",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // A crash handler that throws would hide the original error. Swallow.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // Stop the timer before tearing down the container: a tick firing
        // mid-disposal would resolve services that are already gone.
        _services?.GetService<IAutoSaveService>()?.Stop();

        // Clean exit: delete the recovery snapshot, so its presence at the next
        // launch unambiguously means a crash. Only reached on a normal shutdown;
        // a crash never runs OnExit, which is exactly why the snapshot survives.
        _services?.GetService<CrashRecoveryCoordinator>()?.ClearForCleanExit();

        _services?.Dispose();
        base.OnExit(e);
    }
}
