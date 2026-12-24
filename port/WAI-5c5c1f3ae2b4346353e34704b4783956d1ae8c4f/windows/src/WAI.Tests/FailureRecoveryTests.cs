using WAI.Core;
using Xunit;

namespace WAI.Tests;

public sealed class FailureRecoveryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "WAI-recovery-" + Guid.NewGuid().ToString("N"));

    public FailureRecoveryTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch { }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HelperThatCannotStartLeavesFilesQueued(bool died)
    {
        string files = Path.Combine(_root, "files");
        Directory.CreateDirectory(files);
        for (int i = 0; i < 20; i++)
            File.WriteAllText(Path.Combine(files, $"note{i}.txt"), $"healthy text number {i} with enough words to index");
        using var store = new IndexStore(Path.Combine(_root, "db"));

        for (int run = 0; run < 4; run++)
        {
            var error = Assert.Throws<WorkerError>(() => Index(store, files,
                () => throw (died ? WorkerError.Died("startup") : WorkerError.Failed("startup"))));
            Assert.Equal(WorkerError.Kind.NotStarted, error.Failure);
            Assert.All(store.FilesUnder([files]), f => Assert.Equal("pending", f.State));
        }

        Index(store, files, () => new ZeroEmbedder());
        Assert.Equal(20, store.FilesUnder([files]).Count(f => f.State == "done"));
    }

    [Fact]
    public void HelperThatDiesOnAFileStillCountsAgainstTheFile()
    {
        string files = Path.Combine(_root, "files");
        Directory.CreateDirectory(files);
        File.WriteAllText(Path.Combine(files, "poison.txt"), "text the helper always dies on, several words long");
        using var store = new IndexStore(Path.Combine(_root, "db"));

        for (int run = 0; run < 4; run++) Index(store, files, () => new ZeroEmbedder { Dies = true });

        Assert.Equal("failed", Assert.Single(store.FilesUnder([files])).State);
    }

    [Fact]
    public void ClearingAFolderLeavesItsNeighboursAlone()
    {
        string docs = Path.Combine(_root, "Docs"), deeper = Path.Combine(docs, "2024");
        string[] neighbours = [Path.Combine(_root, "Docs-old"), Path.Combine(_root, "Docs0"), Path.Combine(_root, "Doc")];
        foreach (string folder in (string[])[deeper, .. neighbours])
        {
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "note.txt"), "enough words to be indexed as one passage");
        }
        using var store = new IndexStore(Path.Combine(_root, "db"));
        Index(store, _root, () => new ZeroEmbedder());
        Assert.Equal(1, store.GetFolderStats(docs.ToUpperInvariant()).Files);

        store.ClearVectors([docs]);

        Assert.Equal("pending", Assert.Single(store.FilesUnder([docs])).State);
        Assert.Equal(0, store.GetFolderStats(docs).Vectors);
        Assert.All(store.FilesUnder(neighbours), f => Assert.Equal("done", f.State));
        Assert.All(neighbours, folder => Assert.True(store.GetFolderStats(folder).Vectors > 0));

        // A single file can be cleared too.
        store.ClearVectors([Path.Combine(neighbours[0], "note.txt")]);
        Assert.Equal(["done", "done", "pending"], store.FilesUnder(neighbours).Select(f => f.State).Order());
    }

    [Fact]
    public void AnEmptyFolderListNeverEmptiesTheIndex()
    {
        File.WriteAllText(Path.Combine(_root, "note.txt"), "enough words to be indexed as one passage");
        using var store = new IndexStore(Path.Combine(_root, "db"));
        Index(store, _root, () => new ZeroEmbedder());

        Assert.Equal(0, store.GetOrphanedStats([]).Files);
        Assert.Equal(0, store.Prune([]));
        Assert.Equal(0, store.PurgeOrphaned([]));
        store.ClearVectors([]);
        Assert.All(store.FilesUnder([_root]), f => Assert.Equal("done", f.State));
        Assert.True(store.GetFolderStats(_root).Vectors > 0);

        // Null still means the whole index.
        store.ClearVectors(null);
        Assert.Equal(0, store.GetFolderStats(_root).Vectors);
        Assert.NotEqual(0, store.PurgeOrphaned([Path.Combine(_root, "elsewhere")]));
    }

    [Fact]
    public void DatabaseErrorsBehindEmptyStatisticsAreLoggedOnce()
    {
        var log = new List<string>();
        using var store = new IndexStore(Path.Combine(_root, "db"));
        store.Db.Execute("ALTER TABLE files RENAME TO lost_files");
        try
        {
            LocalLog.Sink = log.Add;
            for (int i = 0; i < 3; i++) Assert.Equal(0, store.GetFileCounts().TotalFiles);
        }
        finally { LocalLog.Sink = null; }

        Assert.Contains("file counts", Assert.Single(log));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndexThatCannotBeOpenedCanBeMovedAside(bool damagedInside)
    {
        const string name = "broken.db";
        string path = Path.Combine(_root, name);
        if (damagedInside)
        {
            using (new IndexStore(_root, name)) { }
            using var file = File.OpenWrite(path);
            file.Position = 100;
            file.Write(Enumerable.Repeat((byte)0xEE, 6000).ToArray());
        }
        else
        {
            File.WriteAllText(path, new string('x', 8192));
        }

        Assert.ThrowsAny<Exception>(() => new IndexStore(_root, name));
        File.Move(path, path + ".aside");
        using var fresh = new IndexStore(_root, name);
        Assert.Empty(fresh.FilesUnder([_root]));
    }

    private static void Index(IndexStore store, string folder, Func<IEmbedder> embedder)
    {
        var options = new IndexOptions();
        var extractor = new DefaultExtractor(options, new WicImageDecoder(), new CompositeOcrEngine(),
            new PdfiumEngine("none.dll"), new FFmpegPaths("none", "none"), null, default);
        using var indexer = new Indexer(store, options, new Crawler(), embedder, extractor);
        indexer.ResetOnModelChange = (_, _) => { };
        indexer.Sync([folder]);
        indexer.Run(shouldStop: () => false, onEvent: _ => { });
    }

    private sealed class ZeroEmbedder : IEmbedder
    {
        public bool Dies { get; init; }
        public WorkerInfo Info { get; } = new("test", "fixture", "words-only", "none", Vectors.Dimension, true, null);
        public float[][] EmbedTexts(IReadOnlyList<string> texts) => Dies
            ? throw WorkerError.Died("on this text")
            : texts.Select(_ => new float[Vectors.Dimension]).ToArray();
        public Embedding[] EmbedImages(IReadOnlyList<string> paths, int budget) => paths.Select(_ => new Embedding(null, "x")).ToArray();
        public Embedding[] EmbedAudio(IReadOnlyList<string> paths) => paths.Select(_ => new Embedding(null, "x")).ToArray();
        public void Close() { }
        public void Dispose() { }
    }
}
