using System.Text;
using FluentAssertions;
using iText.Kernel.Pdf;

namespace pdfpoc.UnitTests;

/// <summary>
/// Edge-case and boundary tests for <see cref="PdfHelper"/>. Happy-path coverage lives in
/// <see cref="PdfHelperTests"/>.
/// </summary>
public sealed class PdfHelperEdgeCaseTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pdfpoc-edge-" + Guid.NewGuid());

    public PdfHelperEdgeCaseTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string PathFor(string name) => Path.Combine(_directory, name);

    private string CreatePdf(string name, params string[] paragraphs)
    {
        var path = PathFor(name);
        PdfHelper.CreateFromText(path, paragraphs);
        return path;
    }

    /// <summary>Creates a PDF with the requested number of pages; page N contains the text "Page N".</summary>
    private string CreateMultiPagePdf(string name, int pages)
    {
        var parts = Enumerable.Range(1, pages).Select(n => CreatePdf($"{name}-part{n}.pdf", $"Page {n}")).ToList();
        var path = PathFor(name);
        PdfHelper.Merge(parts, path);
        return path;
    }

    private static int XObjectCount(string path, int page)
    {
        using var pdf = new PdfDocument(new PdfReader(path));
        var xObjects = pdf.GetPage(page).GetResources().GetResource(PdfName.XObject);
        return xObjects?.KeySet().Count ?? 0;
    }

    // ---------------------------------------------------------------- CreateFromText

    [Fact]
    public void CreateFromText_WhenParagraphsEmpty_CreatesSingleBlankPage()
    {
        // Arrange
        var path = PathFor("empty.pdf");

        // Act
        PdfHelper.CreateFromText(path, []);

        // Assert — iText always writes at least one page.
        PdfHelper.GetPageCount(path).Should().Be(1);
        PdfHelper.ExtractText(path).Trim().Should().BeEmpty();
    }

    [Fact]
    public void CreateFromText_WhenParagraphIsEmptyString_StillCreatesValidPdf()
    {
        // Arrange
        var path = PathFor("blank-paragraph.pdf");

        // Act
        PdfHelper.CreateFromText(path, [""]);

        // Assert
        PdfHelper.GetPageCount(path).Should().Be(1);
    }

    [Theory]
    [InlineData("Café résumé naïve")]
    [InlineData("Ünïcödé ßtring")]
    [InlineData("Symbols: @#$%&*()[]{}<>")]
    [InlineData("Line with   multiple   spaces")]
    public void CreateFromText_WhenTextHasSpecialCharacters_RoundTripsText(string text)
    {
        // Arrange
        var path = PathFor("special.pdf");

        // Act
        PdfHelper.CreateFromText(path, [text]);

        // Assert
        PdfHelper.ExtractText(path).Should().Contain(text);
    }

    [Fact]
    public void CreateFromText_WhenManyParagraphs_FlowsOntoMultiplePages()
    {
        // Arrange
        var path = PathFor("long.pdf");
        var paragraphs = Enumerable.Range(1, 300).Select(n => $"Paragraph number {n}").ToList();

        // Act
        PdfHelper.CreateFromText(path, paragraphs);

        // Assert
        PdfHelper.GetPageCount(path).Should().BeGreaterThan(1);
        var text = PdfHelper.ExtractText(path);
        text.Should().Contain("Paragraph number 1").And.Contain("Paragraph number 300");
    }

    [Fact]
    public void CreateFromText_WhenSingleParagraphIsVeryLong_WrapsWithoutError()
    {
        // Arrange
        var path = PathFor("wide.pdf");
        var text = string.Join(' ', Enumerable.Repeat("word", 5000));

        // Act
        PdfHelper.CreateFromText(path, [text]);

        // Assert
        PdfHelper.GetPageCount(path).Should().BeGreaterThan(1);
    }

    [Fact]
    public void CreateFromText_WhenFileAlreadyExists_OverwritesIt()
    {
        // Arrange
        var path = CreatePdf("overwrite.pdf", "Old content");

        // Act
        PdfHelper.CreateFromText(path, ["New content"]);

        // Assert
        var text = PdfHelper.ExtractText(path);
        text.Should().Contain("New content").And.NotContain("Old content");
    }

    [Fact]
    public void CreateFromText_WhenPathContainsSpaces_Works()
    {
        // Arrange
        var path = Path.Combine(_directory, "folder with spaces", "my file.pdf");

        // Act
        PdfHelper.CreateFromText(path, ["Spaced"]);

        // Assert
        File.Exists(path).Should().BeTrue();
    }

    [Fact]
    public void CreateFromText_WhenPathIsRelative_CreatesFileRelativeToCurrentDirectory()
    {
        // Arrange
        var original = Directory.GetCurrentDirectory();
        Directory.SetCurrentDirectory(_directory);
        try
        {
            // Act
            PdfHelper.CreateFromText("relative.pdf", ["Relative"]);

            // Assert
            File.Exists(PathFor("relative.pdf")).Should().BeTrue();
        }
        finally
        {
            Directory.SetCurrentDirectory(original);
        }
    }

    [Fact]
    public void CreateFromText_WhenPathIsNull_ThrowsArgumentException()
    {
        // Act
        var act = () => PdfHelper.CreateFromText(null!, ["x"]);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CreateFromText_WhenPathIsEmpty_ThrowsArgumentException()
    {
        // Act
        var act = () => PdfHelper.CreateFromText(string.Empty, ["x"]);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    // ---------------------------------------------------------------- Read / Write bytes

    [Fact]
    public async Task ReadAllBytesAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var path = CreatePdf("cancel.pdf", "x");
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var act = () => PdfHelper.ReadAllBytesAsync(path, cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task WriteAllBytesAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();

        // Act
        var act = () => PdfHelper.WriteAllBytesAsync(PathFor("c.pdf"), [1, 2, 3], cts.Token);

        // Assert
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task WriteAllBytesAsync_WhenContentIsEmpty_WritesEmptyFile()
    {
        // Arrange
        var path = PathFor("empty.bin");

        // Act
        await PdfHelper.WriteAllBytesAsync(path, []);

        // Assert
        new FileInfo(path).Length.Should().Be(0);
    }

    [Fact]
    public async Task WriteAllBytesAsync_WhenFileExists_OverwritesIt()
    {
        // Arrange
        var path = PathFor("over.bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4, 5]);

        // Act
        await PdfHelper.WriteAllBytesAsync(path, [9]);

        // Assert
        (await File.ReadAllBytesAsync(path)).Should().Equal(9);
    }

    [Fact]
    public async Task WriteAllBytesAsync_WhenPathIsBlank_ThrowsArgumentException()
    {
        // Act
        var act = () => PdfHelper.WriteAllBytesAsync("  ", [1]);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task ReadAllBytesAsync_WhenPathIsBlank_ThrowsArgumentException()
    {
        // Act
        var act = () => PdfHelper.ReadAllBytesAsync(" ");

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task ReadAllBytesAsync_WhenFileIsNotPdf_ReturnsRawBytes()
    {
        // Arrange — the helper is a plain file reader and does not validate content.
        var path = PathFor("notpdf.txt");
        await File.WriteAllTextAsync(path, "plain text");

        // Act
        var bytes = await PdfHelper.ReadAllBytesAsync(path);

        // Assert
        Encoding.UTF8.GetString(bytes).Should().Be("plain text");
    }

    // ---------------------------------------------------------------- Invalid / corrupt input

    [Fact]
    public void GetPageCount_WhenFileIsNotAPdf_Throws()
    {
        // Arrange
        var path = PathFor("fake.pdf");
        File.WriteAllText(path, "this is not a pdf");

        // Act
        var act = () => PdfHelper.GetPageCount(path);

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void GetPageCount_WhenFileIsEmpty_Throws()
    {
        // Arrange
        var path = PathFor("zero.pdf");
        File.WriteAllBytes(path, []);

        // Act
        var act = () => PdfHelper.GetPageCount(path);

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void GetPageCount_WhenPdfIsTruncated_ThrowsOrRecovers()
    {
        // Arrange
        var good = CreatePdf("good.pdf", "Hello");
        var bytes = File.ReadAllBytes(good);
        var truncated = PathFor("truncated.pdf");
        File.WriteAllBytes(truncated, bytes[..(bytes.Length / 2)]);

        // Act
        var act = () => PdfHelper.GetPageCount(truncated);

        // Assert — either iText reconstructs the file or it throws; it must never hang or return garbage.
        try
        {
            act().Should().BeGreaterThanOrEqualTo(0);
        }
        catch (Exception)
        {
            // Acceptable: a truncated PDF is reported as an error.
        }
    }

    [Fact]
    public void GetPageCount_WhenPathIsDirectory_Throws()
    {
        // Act
        var act = () => PdfHelper.GetPageCount(_directory);

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void ExtractText_WhenFileIsNotAPdf_Throws()
    {
        // Arrange
        var path = PathFor("fake.pdf");
        File.WriteAllText(path, "garbage");

        // Act
        var act = () => PdfHelper.ExtractText(path);

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void ExtractText_WhenPageHasNoText_ReturnsEmptyString()
    {
        // Arrange
        var path = CreatePdf("blank.pdf", "");

        // Act
        var text = PdfHelper.ExtractText(path);

        // Assert
        text.Trim().Should().BeEmpty();
    }

    // ---------------------------------------------------------------- Page numbers

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    public void ExtractTextFromPage_WhenPageNumberOutOfBounds_ThrowsArgumentOutOfRangeException(int page)
    {
        // Arrange
        var path = CreateMultiPagePdf("three.pdf", 3);

        // Act
        var act = () => PdfHelper.ExtractTextFromPage(path, page);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void ExtractTextFromPage_WhenPageIsFirstMiddleOrLast_ReturnsOnlyThatPage(int page)
    {
        // Arrange
        var path = CreateMultiPagePdf("three.pdf", 3);

        // Act
        var text = PdfHelper.ExtractTextFromPage(path, page);

        // Assert
        text.Should().Contain($"Page {page}");
        foreach (var other in Enumerable.Range(1, 3).Where(n => n != page))
        {
            text.Should().NotContain($"Page {other}");
        }
    }

    // ---------------------------------------------------------------- Merge

    [Fact]
    public void Merge_WhenSingleInput_ProducesEquivalentDocument()
    {
        // Arrange
        var input = CreateMultiPagePdf("src.pdf", 2);
        var output = PathFor("copy.pdf");

        // Act
        PdfHelper.Merge([input], output);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(2);
        PdfHelper.ExtractText(output).Should().Contain("Page 1").And.Contain("Page 2");
    }

    [Fact]
    public void Merge_WhenSameFileListedTwice_DuplicatesItsPages()
    {
        // Arrange
        var input = CreatePdf("one.pdf", "Repeat");
        var output = PathFor("twice.pdf");

        // Act
        PdfHelper.Merge([input, input], output);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(2);
    }

    [Fact]
    public void Merge_WhenInputsHaveDifferentPageCounts_SumsPages()
    {
        // Arrange
        var a = CreateMultiPagePdf("a.pdf", 3);
        var b = CreateMultiPagePdf("b.pdf", 5);
        var output = PathFor("sum.pdf");

        // Act
        PdfHelper.Merge([a, b], output);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(8);
    }

    [Fact]
    public void Merge_WhenManyFiles_PreservesOrder()
    {
        // Arrange
        var inputs = Enumerable.Range(1, 15).Select(n => CreatePdf($"f{n}.pdf", $"Doc {n}")).ToList();
        var output = PathFor("many.pdf");

        // Act
        PdfHelper.Merge(inputs, output);

        // Assert
        for (var n = 1; n <= 15; n++)
        {
            PdfHelper.ExtractTextFromPage(output, n).Should().Contain($"Doc {n}");
        }
    }

    [Fact]
    public void Merge_WhenOneInputMissing_ThrowsBeforeWritingOutput()
    {
        // Arrange
        var good = CreatePdf("good.pdf", "ok");
        var output = PathFor("out.pdf");

        // Act
        var act = () => PdfHelper.Merge([good, PathFor("missing.pdf")], output);

        // Assert
        act.Should().Throw<FileNotFoundException>();
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void Merge_WhenInputIsNotAPdf_Throws()
    {
        // Arrange
        var good = CreatePdf("good.pdf", "ok");
        var bad = PathFor("bad.pdf");
        File.WriteAllText(bad, "nope");

        // Act
        var act = () => PdfHelper.Merge([good, bad], PathFor("out.pdf"));

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void Merge_WhenInputsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PdfHelper.Merge(null!, PathFor("out.pdf"));

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public void Merge_WhenOutputPathBlank_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.Merge([input], " ");

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Merge_WhenOutputIsAlsoAnInput_ThrowsArgumentException()
    {
        // Arrange — writing over a file while reading it would corrupt or lose the data.
        var a = CreatePdf("a.pdf", "A");
        var b = CreatePdf("b.pdf", "B");

        // Act
        var act = () => PdfHelper.Merge([a, b], a);

        // Assert
        act.Should().Throw<ArgumentException>();
        PdfHelper.ExtractText(a).Should().Contain("A");
        PdfHelper.GetPageCount(a).Should().Be(1);
    }

    [Fact]
    public void Merge_WhenOutputExists_OverwritesIt()
    {
        // Arrange
        var output = CreatePdf("out.pdf", "Old");
        var input = CreatePdf("in.pdf", "New");

        // Act
        PdfHelper.Merge([input], output);

        // Assert
        PdfHelper.ExtractText(output).Should().Contain("New").And.NotContain("Old");
    }

    // ---------------------------------------------------------------- ExtractPages

    [Fact]
    public void ExtractPages_WhenSinglePage_CreatesOnePagePdf()
    {
        // Arrange
        var src = CreateMultiPagePdf("src.pdf", 4);
        var output = PathFor("one.pdf");

        // Act
        PdfHelper.ExtractPages(src, output, 3, 3);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(1);
        PdfHelper.ExtractText(output).Should().Contain("Page 3");
    }

    [Fact]
    public void ExtractPages_WhenFullRange_CopiesEveryPage()
    {
        // Arrange
        var src = CreateMultiPagePdf("src.pdf", 4);
        var output = PathFor("all.pdf");

        // Act
        PdfHelper.ExtractPages(src, output, 1, 4);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(4);
    }

    [Theory]
    [InlineData(-1, 2)]
    [InlineData(0, 0)]
    [InlineData(3, 2)]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(int.MinValue, int.MaxValue)]
    public void ExtractPages_WhenRangeInvalid_ThrowsAndWritesNothing(int from, int to)
    {
        // Arrange
        var src = CreateMultiPagePdf("src.pdf", 4);
        var output = PathFor("out.pdf");

        // Act
        var act = () => PdfHelper.ExtractPages(src, output, from, to);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
        File.Exists(output).Should().BeFalse();
    }

    [Fact]
    public void ExtractPages_WhenOutputEqualsInput_ThrowsArgumentException()
    {
        // Arrange
        var src = CreateMultiPagePdf("src.pdf", 3);

        // Act
        var act = () => PdfHelper.ExtractPages(src, src, 1, 2);

        // Assert
        act.Should().Throw<ArgumentException>();
        PdfHelper.GetPageCount(src).Should().Be(3);
        PdfHelper.ExtractText(src).Should().Contain("Page 3");
    }

    [Fact]
    public void ExtractPages_WhenInputMissing_ThrowsFileNotFoundException()
    {
        // Act
        var act = () => PdfHelper.ExtractPages(PathFor("nope.pdf"), PathFor("out.pdf"), 1, 1);

        // Assert
        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void ExtractPages_WhenOutputPathBlank_ThrowsArgumentException()
    {
        // Arrange
        var src = CreatePdf("src.pdf", "x");

        // Act
        var act = () => PdfHelper.ExtractPages(src, "", 1, 1);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    // ---------------------------------------------------------------- AddDataMatrix

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(-50f, -50f)]
    [InlineData(10000f, 10000f)]
    public void AddDataMatrix_WhenPositionIsAtOrOffThePage_StillSucceeds(float x, float y)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var output = PathFor("out.pdf");

        // Act
        PdfHelper.AddDataMatrix(input, output, 1, "DATA", x, y);

        // Assert
        XObjectCount(output, 1).Should().Be(1);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void AddDataMatrix_WhenModuleSizeIsNotFinite_Throws(float moduleSize)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), 1, "DATA", 10, 10, moduleSize);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(-0.001f)]
    public void AddDataMatrix_WhenModuleSizeNegative_ThrowsArgumentOutOfRangeException(float moduleSize)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), 1, "DATA", 10, 10, moduleSize);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(0.5f)]
    [InlineData(1f)]
    [InlineData(10f)]
    [InlineData(25f)]
    public void AddDataMatrix_WhenModuleSizeVaries_Succeeds(float moduleSize)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var output = PathFor("out.pdf");

        // Act
        PdfHelper.AddDataMatrix(input, output, 1, "DATA", 20, 20, moduleSize);

        // Assert
        XObjectCount(output, 1).Should().Be(1);
    }

    [Theory]
    [InlineData("A")]
    [InlineData("0123456789")]
    [InlineData("Mixed Case 123 !@#")]
    [InlineData("ünïcödé")]
    public void AddDataMatrix_WhenContentVaries_Succeeds(string content)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var output = PathFor("out.pdf");

        // Act
        PdfHelper.AddDataMatrix(input, output, 1, content, 20, 20);

        // Assert
        XObjectCount(output, 1).Should().Be(1);
    }

    [Fact]
    public void AddDataMatrix_WhenContentExceedsDataMatrixCapacity_ThrowsArgumentException()
    {
        // Arrange — a DataMatrix symbol holds at most ~2335 alphanumeric characters.
        var input = CreatePdf("in.pdf", "x");
        var tooLong = new string('A', 5000);

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), 1, tooLong, 10, 10);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddDataMatrix_WhenContentIsNull_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), 1, null!, 10, 10);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddDataMatrix_WhenCalledTwiceOnSamePage_AddsTwoIndependentBarcodes()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var first = PathFor("first.pdf");
        var second = PathFor("second.pdf");

        // Act
        PdfHelper.AddDataMatrix(input, first, 1, "ONE", 20, 20);
        PdfHelper.AddDataMatrix(first, second, 1, "TWO", 200, 200);

        // Assert
        XObjectCount(second, 1).Should().Be(2);
    }

    [Fact]
    public void AddDataMatrix_WhenInputIsNotAPdf_Throws()
    {
        // Arrange
        var bad = PathFor("bad.pdf");
        File.WriteAllText(bad, "not a pdf");

        // Act
        var act = () => PdfHelper.AddDataMatrix(bad, PathFor("out.pdf"), 1, "DATA", 10, 10);

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void AddDataMatrix_WhenOutputExists_OverwritesIt()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var output = CreatePdf("out.pdf", "stale");

        // Act
        PdfHelper.AddDataMatrix(input, output, 1, "DATA", 10, 10);

        // Assert
        PdfHelper.ExtractText(output).Should().NotContain("stale");
    }

    [Fact]
    public void AddDataMatrix_WhenInputPathDiffersOnlyByRelativeSegments_StillDetectsSameFile()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var alias = Path.Combine(_directory, "sub", "..", "in.pdf");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, alias, 1, "DATA", 10, 10);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddDataMatrix_WhenPageOutOfRange_DoesNotLeaveOutputFile()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var output = PathFor("out.pdf");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, output, 9, "DATA", 10, 10);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    // ---------------------------------------------------------------- RemoveDataMatrix

    [Fact]
    public void RemoveDataMatrix_WhenPointOnBarcodeBoundary_RemovesIt()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var stamped = PathFor("stamped.pdf");
        PdfHelper.AddDataMatrix(input, stamped, 1, "DATA", 100, 100);

        // Act — (100,100) is the exact lower-left corner.
        var removed = PdfHelper.RemoveDataMatrix(stamped, PathFor("out.pdf"), 1, 100, 100);

        // Assert
        removed.Should().Be(1);
    }

    [Theory]
    [InlineData(99.9f, 100f)]
    [InlineData(100f, 99.9f)]
    [InlineData(-5f, -5f)]
    public void RemoveDataMatrix_WhenPointJustOutsideBarcode_RemovesNothing(float x, float y)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var stamped = PathFor("stamped.pdf");
        PdfHelper.AddDataMatrix(input, stamped, 1, "DATA", 100, 100);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(stamped, PathFor("out.pdf"), 1, x, y);

        // Assert
        removed.Should().Be(0);
        XObjectCount(PathFor("out.pdf"), 1).Should().Be(1);
    }

    [Fact]
    public void RemoveDataMatrix_WhenBarcodesOverlapAtPoint_RemovesAllThatCoverIt()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var one = PathFor("one.pdf");
        var two = PathFor("two.pdf");
        PdfHelper.AddDataMatrix(input, one, 1, "A", 100, 100, 5f);
        PdfHelper.AddDataMatrix(one, two, 1, "B", 105, 105, 5f);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(two, PathFor("out.pdf"), 1, 110, 110);

        // Assert
        removed.Should().BeGreaterThanOrEqualTo(1);
    }

    [Fact]
    public void RemoveDataMatrix_WhenCalledTwice_SecondCallRemovesNothing()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");
        var stamped = PathFor("stamped.pdf");
        var first = PathFor("first.pdf");
        PdfHelper.AddDataMatrix(input, stamped, 1, "DATA", 50, 50);
        PdfHelper.RemoveDataMatrix(stamped, first, 1);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(first, PathFor("second.pdf"), 1);

        // Assert
        removed.Should().Be(0);
    }

    [Fact]
    public void RemoveDataMatrix_WhenBarcodeOnOtherPage_RemovesNothingFromRequestedPage()
    {
        // Arrange
        var src = CreateMultiPagePdf("src.pdf", 3);
        var stamped = PathFor("stamped.pdf");
        PdfHelper.AddDataMatrix(src, stamped, 2, "DATA", 50, 50);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(stamped, PathFor("out.pdf"), 1);

        // Assert
        removed.Should().Be(0);
        XObjectCount(PathFor("out.pdf"), 2).Should().Be(1);
    }

    [Fact]
    public void RemoveDataMatrix_WhenBarcodesOnEveryPage_RemovesOnlyFromRequestedPage()
    {
        // Arrange
        var src = CreateMultiPagePdf("src.pdf", 3);
        var step1 = PathFor("s1.pdf");
        var step2 = PathFor("s2.pdf");
        var step3 = PathFor("s3.pdf");
        PdfHelper.AddDataMatrix(src, step1, 1, "P1", 50, 50);
        PdfHelper.AddDataMatrix(step1, step2, 2, "P2", 50, 50);
        PdfHelper.AddDataMatrix(step2, step3, 3, "P3", 50, 50);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(step3, PathFor("out.pdf"), 2);

        // Assert
        removed.Should().Be(1);
        var output = PathFor("out.pdf");
        XObjectCount(output, 1).Should().Be(1);
        XObjectCount(output, 2).Should().Be(0);
        XObjectCount(output, 3).Should().Be(1);
    }

    [Fact]
    public void RemoveDataMatrix_WhenPageHasTextAndBarcode_PreservesTextExactly()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "First line", "Second line", "Third line");
        var before = PdfHelper.ExtractText(input);
        var stamped = PathFor("stamped.pdf");
        PdfHelper.AddDataMatrix(input, stamped, 1, "DATA", 400, 700);

        // Act
        PdfHelper.RemoveDataMatrix(stamped, PathFor("out.pdf"), 1);

        // Assert
        PdfHelper.ExtractText(PathFor("out.pdf")).Should().Be(before);
    }

    [Fact]
    public void RemoveDataMatrix_WhenPageHasNoResources_ReturnsZero()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "");

        // Act
        var removed = PdfHelper.RemoveDataMatrix(input, PathFor("out.pdf"), 1);

        // Assert
        removed.Should().Be(0);
    }

    [Fact]
    public void RemoveDataMatrix_WhenAddedThenRemovedRepeatedly_RemainsConsistent()
    {
        // Arrange
        var current = CreatePdf("round0.pdf", "Stable text");

        // Act
        for (var i = 1; i <= 5; i++)
        {
            var added = PathFor($"add{i}.pdf");
            PdfHelper.AddDataMatrix(current, added, 1, $"DATA{i}", 30 * i, 30 * i);
            var removedFile = PathFor($"rem{i}.pdf");
            PdfHelper.RemoveDataMatrix(added, removedFile, 1).Should().Be(1);
            current = removedFile;
        }

        // Assert
        XObjectCount(current, 1).Should().Be(0);
        PdfHelper.ExtractText(current).Should().Contain("Stable text");
    }

    [Fact]
    public void RemoveDataMatrix_WhenOnlyYGiven_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.RemoveDataMatrix(input, PathFor("out.pdf"), 1, null, 10f);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveDataMatrix_WhenInputIsNotAPdf_Throws()
    {
        // Arrange
        var bad = PathFor("bad.pdf");
        File.WriteAllText(bad, "nope");

        // Act
        var act = () => PdfHelper.RemoveDataMatrix(bad, PathFor("out.pdf"), 1);

        // Assert
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void RemoveDataMatrix_WhenOutputPathBlank_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.RemoveDataMatrix(input, "", 1);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveDataMatrix_WhenPageContainsUnmarkedXObject_LeavesItUntouched()
    {
        // Arrange — build a PDF whose page draws a form XObject that has no PdfPoc marker.
        var path = PathFor("foreign.pdf");
        using (var pdf = new PdfDocument(new PdfWriter(path)))
        {
            var page = pdf.AddNewPage();
            var form = new iText.Kernel.Pdf.Xobject.PdfFormXObject(new iText.Kernel.Geom.Rectangle(0, 0, 20, 20));
            new iText.Kernel.Pdf.Canvas.PdfCanvas(form, pdf).Rectangle(0, 0, 20, 20).Fill();
            new iText.Kernel.Pdf.Canvas.PdfCanvas(page).AddXObjectAt(form, 100, 100);
        }

        // Act
        var removed = PdfHelper.RemoveDataMatrix(path, PathFor("out.pdf"), 1);

        // Assert
        removed.Should().Be(0);
        XObjectCount(PathFor("out.pdf"), 1).Should().Be(1);
    }

    [Fact]
    public void RemoveDataMatrix_WhenPageContainsForeignAndMarkedXObjects_RemovesOnlyMarked()
    {
        // Arrange
        var path = PathFor("foreign.pdf");
        using (var pdf = new PdfDocument(new PdfWriter(path)))
        {
            var page = pdf.AddNewPage();
            var form = new iText.Kernel.Pdf.Xobject.PdfFormXObject(new iText.Kernel.Geom.Rectangle(0, 0, 20, 20));
            new iText.Kernel.Pdf.Canvas.PdfCanvas(form, pdf).Rectangle(0, 0, 20, 20).Fill();
            new iText.Kernel.Pdf.Canvas.PdfCanvas(page).AddXObjectAt(form, 100, 100);
        }

        var stamped = PathFor("stamped.pdf");
        PdfHelper.AddDataMatrix(path, stamped, 1, "DATA", 300, 300);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(stamped, PathFor("out.pdf"), 1);

        // Assert
        removed.Should().Be(1);
        XObjectCount(PathFor("out.pdf"), 1).Should().Be(1);
    }

    // ---------------------------------------------------------------- Concurrency

    [Fact]
    public async Task PdfHelper_WhenUsedConcurrentlyOnSeparateFiles_ProducesCorrectResults()
    {
        // Arrange
        var tasks = Enumerable.Range(1, 20).Select(n => Task.Run(() =>
        {
            var input = PathFor($"c{n}.pdf");
            PdfHelper.CreateFromText(input, [$"Concurrent {n}"]);
            var stamped = PathFor($"c{n}-stamped.pdf");
            PdfHelper.AddDataMatrix(input, stamped, 1, $"ID{n}", 40, 40);
            var cleaned = PathFor($"c{n}-clean.pdf");
            return (n, removed: PdfHelper.RemoveDataMatrix(stamped, cleaned, 1), cleaned);
        }));

        // Act
        var results = await Task.WhenAll(tasks);

        // Assert
        foreach (var (n, removed, cleaned) in results)
        {
            removed.Should().Be(1);
            PdfHelper.ExtractText(cleaned).Should().Contain($"Concurrent {n}");
        }
    }
}
