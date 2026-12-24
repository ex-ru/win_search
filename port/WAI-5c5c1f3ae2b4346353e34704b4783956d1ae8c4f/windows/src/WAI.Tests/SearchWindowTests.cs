using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using WAI.App;
using WAI.Core;
using Xunit;
using WpfButton = System.Windows.Controls.Button;
using WpfListBox = System.Windows.Controls.ListBox;
using WpfTextBox = System.Windows.Controls.TextBox;

namespace WAI.Tests;

[Collection("WPF search window")]
public sealed class SearchWindowTests
{
    private const string SearchTerm = "crystalmarker";

    [Fact]
    public void Clear_button_does_not_allow_pending_search_to_restore_results_or_preview()
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);
        object searchGate = fixture.SearchGate;

        Monitor.Enter(searchGate);
        try
        {
            ui.Invoke(window =>
            {
                RaiseClearClick(window);
                Get<WpfTextBox>(window, "Query").Text = SearchTerm;
            });

            // Allow the 180 ms debounce to dispatch the search, which then
            // blocks on the gate held by this test.
            Thread.Sleep(450);

            ui.Invoke(window =>
            {
                Assert.Equal(SearchTerm, Get<WpfTextBox>(window, "Query").Text);
                Assert.Empty(Get<WpfListBox>(window, "Results").Items);
                RaiseClearClick(window);
                Assert.Empty(Get<WpfListBox>(window, "Results").Items);
                Assert.Equal(Visibility.Collapsed, Get<FrameworkElement>(window, "PreviewBox").Visibility);
            });
        }
        finally
        {
            Monitor.Exit(searchGate);
        }

        // Give the old lexical search time to finish and dispatch its result.
        Thread.Sleep(350);
        AssertEmptyWindow(ui);
    }

    [Fact]
    public void New_text_invalidates_pending_result_while_debounce_is_waiting()
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);
        object searchGate = fixture.SearchGate;

        Monitor.Enter(searchGate);
        try
        {
            ui.Invoke(window =>
            {
                RaiseClearClick(window);
                Get<WpfTextBox>(window, "Query").Text = SearchTerm;
            });

            Thread.Sleep(450);

            ui.Invoke(window =>
            {
                // Extend the debounce so the old completion can be observed
                // before a search for the new text has a chance to replace it.
                GetDebounceTimer(window).Interval = 10_000;
                Get<WpfTextBox>(window, "Query").Text = "no matching phrase";
            });
        }
        finally
        {
            Monitor.Exit(searchGate);
        }

        Thread.Sleep(350);
        var state = ui.Invoke(window => (
            Query: Get<WpfTextBox>(window, "Query").Text,
            ResultCount: Get<WpfListBox>(window, "Results").Items.Count,
            PreviewVisibility: Get<FrameworkElement>(window, "PreviewBox").Visibility));

        Assert.Equal("no matching phrase", state.Query);
        Assert.Equal(0, state.ResultCount);
        Assert.Equal(Visibility.Collapsed, state.PreviewVisibility);
    }

    [Fact]
    public void Type_filter_searches_beyond_the_unfiltered_result_limit()
    {
        using var fixture = new SearchFixture();
        for (int i = 0; i < 65; i++)
            fixture.AddFile($"note-{i}.txt", FileKind.Doc,
                string.Join(" ", Enumerable.Repeat(SearchTerm, 12)));
        string pdfPath = fixture.AddFile("matching.pdf", FileKind.Pdf, SearchTerm + " archived report");
        using var ui = new WindowDispatcher(fixture.Engine);
        ui.Invoke(window => Get<WpfTextBox>(window, "Query").Text = SearchTerm);
        Assert.True(SpinWait.SpinUntil(() => ui.Invoke(window =>
            Get<WpfListBox>(window, "Results").Items.Count == 50), TimeSpan.FromSeconds(10)),
            "The unfiltered result page did not reach its limit.");

        ui.Invoke(window =>
        {
            var filter = Get<WpfButton>(window, "FilterPdf");
            filter.RaiseEvent(new RoutedEventArgs(WpfButton.ClickEvent, filter));
        });
        Assert.True(SpinWait.SpinUntil(() => ui.Invoke(window =>
            Get<WpfListBox>(window, "Results").Items.Cast<ResultItemViewModel>()
                .Any(item => Path.GetFullPath(item.Hit.Path).Equals(Path.GetFullPath(pdfPath), StringComparison.OrdinalIgnoreCase))), TimeSpan.FromSeconds(10)),
            "The PDF filter must query all candidates, including beyond the unfiltered page.");
        ui.Invoke(window =>
        {
            Assert.All(Get<WpfListBox>(window, "Results").Items.Cast<ResultItemViewModel>(),
                item => Assert.Equal("Pdf", item.Hit.Kind));
            Assert.Equal(Loc.FilterAll, Get<WpfButton>(window, "FilterAll").Content);
        });
    }

    [Fact]
    public void Rapid_requests_replace_pending_query_and_clearing_cancels_it()
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);
        Monitor.Enter(fixture.SearchGate);
        try
        {
            ui.Invoke(window => Get<WpfTextBox>(window, "Query").Text = SearchTerm);
            Thread.Sleep(350);
            for (int i = 0; i < 10; i++)
            {
                ui.Invoke(window =>
                {
                    Get<WpfTextBox>(window, "Query").Text = "no-match-" + i;
                    typeof(MainWindow).GetMethod("SearchNow", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
                });
            }
            ui.Invoke(RaiseClearClick);
        }
        finally { Monitor.Exit(fixture.SearchGate); }
        Thread.Sleep(350);
        AssertEmptyWindow(ui);
    }

    private static void AssertEmptyWindow(WindowDispatcher ui)
    {
        var state = ui.Invoke(window => (
            Query: Get<WpfTextBox>(window, "Query").Text,
            ResultCount: Get<WpfListBox>(window, "Results").Items.Count,
            PreviewVisibility: Get<FrameworkElement>(window, "PreviewBox").Visibility));

        Assert.Equal(string.Empty, state.Query);
        Assert.Equal(0, state.ResultCount);
        Assert.Equal(Visibility.Collapsed, state.PreviewVisibility);
    }

    [Fact]
    public void View_mode_toggle_switches_between_list_and_gallery_views()
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);

        ui.Invoke(window =>
        {
            var btnList = Get<WpfButton>(window, "BtnViewList");
            var btnGallery = Get<WpfButton>(window, "BtnViewGallery");
            var results = Get<WpfListBox>(window, "Results");
            var galleryResults = Get<WpfListBox>(window, "GalleryResults");

            // Initial: List view
            Assert.False(window.IsGalleryMode);
            Assert.Equal("Active", btnList.Tag);
            Assert.Equal(Visibility.Visible, results.Visibility);
            Assert.Equal(Visibility.Collapsed, galleryResults.Visibility);

            // Switch to Gallery
            btnGallery.RaiseEvent(new RoutedEventArgs(WpfButton.ClickEvent, btnGallery));
            Assert.True(window.IsGalleryMode);
            Assert.Equal("Active", btnGallery.Tag);
            Assert.Equal(Visibility.Collapsed, results.Visibility);
            Assert.Equal(Visibility.Visible, galleryResults.Visibility);

            // Switch back to List
            btnList.RaiseEvent(new RoutedEventArgs(WpfButton.ClickEvent, btnList));
            Assert.False(window.IsGalleryMode);
            Assert.Equal("Active", btnList.Tag);
            Assert.Equal(Visibility.Visible, results.Visibility);
            Assert.Equal(Visibility.Collapsed, galleryResults.Visibility);
        });
    }

    [Fact]
    public void Gallery_results_selection_and_items_are_synchronized_with_results_list()
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);

        ui.Invoke(window => Get<WpfTextBox>(window, "Query").Text = SearchTerm);

        Assert.True(SpinWait.SpinUntil(() => ui.Invoke(window =>
            Get<WpfListBox>(window, "Results").Items.Count > 0), TimeSpan.FromSeconds(10)),
            "Results did not populate.");

        ui.Invoke(window =>
        {
            var results = Get<WpfListBox>(window, "Results");
            var galleryResults = Get<WpfListBox>(window, "GalleryResults");
            var btnGallery = Get<WpfButton>(window, "BtnViewGallery");

            // Verify both have same item count
            Assert.Equal(results.Items.Count, galleryResults.Items.Count);

            // Switch to Gallery
            btnGallery.RaiseEvent(new RoutedEventArgs(WpfButton.ClickEvent, btnGallery));
            Assert.Equal(results.SelectedIndex, galleryResults.SelectedIndex);

            // Selection in Gallery updates Results
            galleryResults.SelectedIndex = 0;
            Assert.Equal(0, results.SelectedIndex);
        });
    }

    [Theory]
    [InlineData("dark", "#FF242424", "#FFFFFFFF")]
    [InlineData("light", "#FFF8F9FA", "#FF0F172A")]
    public void Theme_colors_reach_the_window_and_its_search_box(string theme, string surface, string queryText)
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);

        ui.Invoke(window =>
        {
            ((Settings)GetField(window, "_settings")).Theme = theme;
            window.ApplyWidgetAppearance();

            Assert.Equal(surface, Get<Border>(window, "Root").Background.ToString());
            Assert.Equal(queryText, Get<WpfTextBox>(window, "Query").Foreground.ToString());
            var clear = Get<WpfButton>(window, "ClearButton");
            Assert.Equal(window.FindResource("ClearButtonBackgroundBrush").ToString(), clear.Background.ToString());
            Assert.Equal(window.FindResource("ClearButtonForegroundBrush").ToString(), clear.Foreground.ToString());
        });
    }

    [Fact]
    public void Theme_change_keeps_percentages_and_the_selected_result()
    {
        using var fixture = new SearchFixture();
        for (int i = 0; i < 4; i++)
            fixture.AddFile($"note-{i}.txt", FileKind.Doc, string.Join(" ", Enumerable.Repeat("filler", i * 40)) + " " + SearchTerm);
        // The best name match scores above 1, so percentages are relative to it.
        fixture.AddFile(SearchTerm + ".txt", FileKind.Doc, SearchTerm);
        using var ui = new WindowDispatcher(fixture.Engine);
        ui.Invoke(window =>
        {
            ((Settings)GetField(window, "_settings")).Theme = "dark";
            window.ApplyWidgetAppearance();
            Get<WpfTextBox>(window, "Query").Text = SearchTerm;
        });
        Assert.True(SpinWait.SpinUntil(() => ui.Invoke(window =>
            Get<WpfListBox>(window, "Results").Items.Count == 6
            && !(bool)GetField(window, "_searchPumpRunning")), TimeSpan.FromSeconds(10)), "Results did not populate.");

        ui.Invoke(window =>
        {
            var results = Get<WpfListBox>(window, "Results");
            var gallery = Get<WpfListBox>(window, "GalleryResults");
            ResultItemViewModel[] Items(WpfListBox list) => list.Items.Cast<ResultItemViewModel>().ToArray();
            var before = Items(results);
            Assert.True(before[0].Hit.Score > 1.0);
            results.SelectedIndex = 2;

            window.ApplyWidgetAppearance();
            Assert.Same(before[0], results.Items[0]);
            Assert.Equal(2, results.SelectedIndex);

            ((Settings)GetField(window, "_settings")).Theme = "light";
            window.ApplyWidgetAppearance();
            Assert.Equal(before.Select(x => x.RelevancePercent), Items(results).Select(x => x.RelevancePercent));
            Assert.NotEqual(before[0].RelevanceBackground.ToString(), Items(results)[0].RelevanceBackground.ToString());
            Assert.Equal(Items(results), Items(gallery));
            Assert.Equal(2, results.SelectedIndex);
            Assert.Equal(2, gallery.SelectedIndex);
            Assert.Equal(Visibility.Visible, Get<FrameworkElement>(window, "PreviewBox").Visibility);
        });
    }

    [Fact]
    public void Dark_and_light_themes_define_the_same_colors()
    {
        using var fixture = new SearchFixture();
        using var ui = new WindowDispatcher(fixture.Engine);

        ui.Invoke(window =>
        {
            Assert.Equal(Keys("Dark"), Keys("Light"));
            static string[] Keys(string theme) => new ResourceDictionary
            {
                Source = new Uri($"/WAIApp;component/Themes/{theme}.xaml", UriKind.Relative),
            }.Keys.Cast<string>().Order(StringComparer.Ordinal).ToArray();
        });
    }

    private static void RaiseClearClick(MainWindow window)
    {
        var button = Get<WpfButton>(window, "ClearButton");
        button.RaiseEvent(new RoutedEventArgs(WpfButton.ClickEvent, button));
    }

    private static T Get<T>(MainWindow window, string name) where T : class =>
        Assert.IsAssignableFrom<T>(window.FindName(name));

    private static System.Timers.Timer GetDebounceTimer(MainWindow window)
    {
        var field = typeof(MainWindow).GetField("_debounce", BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return Assert.IsType<System.Timers.Timer>(field!.GetValue(window));
    }

    private sealed class SearchFixture : IDisposable
    {
        private readonly string _folder = Path.Combine(Path.GetTempPath(), "wai_search_window_" + Guid.NewGuid().ToString("N"));
        private readonly IndexStore _store;

        public Engine Engine { get; }
        public object SearchGate { get; }

        public SearchFixture()
        {
            Directory.CreateDirectory(_folder);
            string path = Path.Combine(_folder, "reference.txt");
            File.WriteAllText(path, "A small indexed note for the WPF search regression.");

            _store = new IndexStore(Path.Combine(_folder, "index"));
            long fileId = _store.Insert(new CrawlCandidate(path, new FileInfo(path).Length, 1, FileKind.Doc));
            _store.AddSegment(fileId, SegmentKind.Chunk, Modality.Text,
                excerpt: "The note contains the unique word crystalmarker.",
                text: "The note contains the unique word crystalmarker.");
            _store.Finish(fileId, "indexed");

            Engine = new Engine(new Settings { Folders = [_folder] });
            SetField(Engine, "_store", _store);
            SetField(Engine, "_searcher", new Searcher(_store, loadVectors: false));
            SetField(Engine, "_queryWorker", new NoOpEmbedder());
            SearchGate = GetField(Engine, "_searchGate");

            Assert.Contains(Engine.Search(SearchTerm), hit =>
                Path.GetFullPath(hit.Path).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase));
        }

        public string AddFile(string name, FileKind kind, string text)
        {
            string path = Path.Combine(_folder, name);
            File.WriteAllText(path, text);
            long id = _store.Insert(new CrawlCandidate(path, new FileInfo(path).Length, 1, kind));
            _store.AddSegment(id, SegmentKind.Chunk, Modality.Text, excerpt: text, text: text);
            _store.Finish(id, "indexed");
            return path;
        }

        public void Dispose()
        {
            Engine.Dispose();
            if (Directory.Exists(_folder))
                Directory.Delete(_folder, recursive: true);
        }
    }

    private sealed class NoOpEmbedder : IEmbedder
    {
        public WorkerInfo Info { get; } = new("test", "fixture", "words-only", "none", Vectors.Dimension, true, null);

        public float[][] EmbedTexts(IReadOnlyList<string> texts) =>
            texts.Select(_ => new float[Vectors.Dimension]).ToArray();

        public Embedding[] EmbedImages(IReadOnlyList<string> paths, int budget) =>
            paths.Select(_ => new Embedding(null, "test fixture")).ToArray();

        public Embedding[] EmbedAudio(IReadOnlyList<string> paths) =>
            paths.Select(_ => new Embedding(null, "test fixture")).ToArray();

        public void Close() { }
        public void Dispose() { }
    }

    private sealed class WindowDispatcher : IDisposable
    {
        private readonly Thread _thread;
        private readonly ManualResetEventSlim _started = new();
        private Dispatcher? _dispatcher;
        private MainWindow? _window;
        private Exception? _startupError;

        public WindowDispatcher(Engine engine)
        {
            _thread = new Thread(() =>
            {
                try
                {
                    _dispatcher = Dispatcher.CurrentDispatcher;
                    _window = new MainWindow(engine, new Settings());
                    _started.Set();
                    Dispatcher.Run();
                }
                catch (Exception ex)
                {
                    _startupError = ex;
                    _started.Set();
                }
            })
            {
                IsBackground = true,
                Name = "WAI WPF search test STA",
            };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();

            Assert.True(_started.Wait(TimeSpan.FromSeconds(10)), "WPF dispatcher did not start.");
            if (_startupError is not null)
                throw new InvalidOperationException("Could not create the WPF search window.", _startupError);
        }

        public void Invoke(Action<MainWindow> action) =>
            _dispatcher!.Invoke(() => action(_window!), DispatcherPriority.Send);

        public T Invoke<T>(Func<MainWindow, T> action) =>
            _dispatcher!.Invoke(() => action(_window!), DispatcherPriority.Send);

        public void Dispose()
        {
            if (_dispatcher is not null && !_dispatcher.HasShutdownStarted)
            {
                _dispatcher.Invoke(() =>
                {
                    try { _window?.Close(); } catch { }
                    _dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
                });
            }

            Assert.True(_thread.Join(TimeSpan.FromSeconds(10)), "WPF dispatcher did not stop.");
            _started.Dispose();
        }
    }

    private static object GetField(object target, string name)
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        return field!.GetValue(target) ?? throw new InvalidOperationException($"Field {name} was null.");
    }

    private static void SetField(object target, string name, object value)
    {
        var field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(field);
        field!.SetValue(target, value);
    }
}

[CollectionDefinition("WPF search window", DisableParallelization = true)]
public sealed class WpfSearchWindowCollection { }
