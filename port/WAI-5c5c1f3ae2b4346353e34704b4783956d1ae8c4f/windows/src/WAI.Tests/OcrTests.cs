using System.IO;
using WAI.Core;
using Xunit;

namespace WAI.Tests;

public class OcrTests
{
    [Fact]
    public void WindowsMediaOcrEngine_Instantiates_WithoutError()
    {
        var ocr = new WindowsMediaOcrEngine();
        Assert.NotNull(ocr);
    }

    [Fact]
    public void WindowsMediaOcrEngine_RecognizesRussianAndEnglishText()
    {
        string samplePath = Path.GetFullPath(@"..\..\..\..\..\..\..\..\testbed\Скриншот-счет.png");
        if (!File.Exists(samplePath))
        {
            samplePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, @"..\..\..\..\..\..\..\testbed\Скриншот-счет.png"));
        }

        if (!File.Exists(samplePath))
        {
            string dir = AppContext.BaseDirectory;
            while (!string.IsNullOrEmpty(dir))
            {
                string candidate = Path.Combine(dir, "testbed", "Скриншот-счет.png");
                if (File.Exists(candidate)) { samplePath = candidate; break; }
                string? parent = Path.GetDirectoryName(dir);
                if (parent == dir || string.IsNullOrEmpty(parent)) break;
                dir = parent;
            }
        }

        Assert.True(File.Exists(samplePath), $"Sample file not found at {samplePath}");

        var ocr = new WindowsMediaOcrEngine();
        string text = ocr.Recognize(samplePath);

        Assert.NotNull(text);
        Assert.NotEmpty(text);
        // Verify key tokens are recognized
        Assert.True(text.Contains("88392") || text.Contains("15400") || text.Contains("PAYMENT") || text.Contains("оплат"),
            $"Expected text not found in OCR result: '{text}'");
    }

    [Fact]
    public void CompositeOcrEngine_DelegatesToFallback_WhenPrimaryEmpty()
    {
        var stubPrimary = new MockOcrEngine("");
        var stubFallback = new MockOcrEngine("Fallback text from Tesseract");

        var composite = new CompositeOcrEngine(stubPrimary, stubFallback);
        string result = composite.Recognize("dummy_path.png");

        Assert.Equal("Fallback text from Tesseract", result);
    }

    [Fact]
    public void CompositeOcrEngine_PrefersPrimary_WhenNonEmpty()
    {
        var stubPrimary = new MockOcrEngine("Primary text from WinRT");
        var stubFallback = new MockOcrEngine("Fallback text");

        var composite = new CompositeOcrEngine(stubPrimary, stubFallback);
        string result = composite.Recognize("dummy_path.png");

        Assert.Equal("Primary text from WinRT", result);
    }

    [Fact]
    public void TesseractOcrEngine_GracefullyHandlesMissingExecutable()
    {
        var tess = new TesseractOcrEngine(customTesseractExe: @"C:\non_existent_path\tesseract.exe");
        string result = tess.Recognize("dummy_probe.png");
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Tesseract_over_its_limit_is_stopped()
    {
        WithFakeTesseract("waitfor /t 2 wai" + Guid.NewGuid().ToString("N") + " 2>nul\r\necho late>\"%~dp0late.txt\"", (exe, folder) =>
        {
            Assert.Equal(string.Empty, new TesseractOcrEngine(exe, limit: TimeSpan.FromMilliseconds(500)).Recognize(exe));
            Thread.Sleep(2500);
            Assert.False(File.Exists(Path.Combine(folder, "late.txt")), "Tesseract was left running.");
        });
    }

    [Fact]
    public void Tesseract_with_many_warnings_still_returns_its_text() =>
        WithFakeTesseract("(for /L %%i in (1,1,3000) do @echo a long warning that fills the pipe buffer quickly 1>&2)\r\necho recognized>\"%~2.txt\"", (exe, _) =>
            Assert.Equal("recognized", new TesseractOcrEngine(exe, limit: TimeSpan.FromSeconds(60)).Recognize(exe)));

    private static void WithFakeTesseract(string script, Action<string, string> test)
    {
        string folder = Path.Combine(Path.GetTempPath(), "wai_ocr_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string exe = Path.Combine(folder, "tesseract.cmd");
            File.WriteAllText(exe, "@echo off\r\n" + script + "\r\n");
            test(exe, folder);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    private sealed class MockOcrEngine : IOcrEngine
    {
        private readonly string _text;
        public bool ReadsArabic => false;
        public MockOcrEngine(string text) => _text = text;
        public string Recognize(string imagePath) => _text;
    }
}
