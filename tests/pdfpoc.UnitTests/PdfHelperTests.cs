using FluentAssertions;

namespace pdfpoc.UnitTests;

public sealed class PdfHelperTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "pdfpoc-tests-" + Guid.NewGuid());

    public PdfHelperTests() => Directory.CreateDirectory(_directory);

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private string PathFor(string name) => Path.Combine(_directory, name);

    private string CreatePdf(string name, params string[] paragraphs)
    {
        var path = PathFor(name);
        PdfHelper.CreateFromText(path, paragraphs);
        return path;
    }

    [Fact]
    public void CreateFromText_WhenParagraphsProvided_CreatesReadablePdf()
    {
        // Arrange
        var path = PathFor("created.pdf");

        // Act
        PdfHelper.CreateFromText(path, ["Hello", "World"]);

        // Assert
        File.Exists(path).Should().BeTrue();
        PdfHelper.GetPageCount(path).Should().Be(1);
        PdfHelper.ExtractText(path).Should().Contain("Hello").And.Contain("World");
    }

    [Fact]
    public void CreateFromText_WhenDirectoryDoesNotExist_CreatesDirectory()
    {
        // Arrange
        var path = Path.Combine(_directory, "nested", "dir", "out.pdf");

        // Act
        PdfHelper.CreateFromText(path, ["Hi"]);

        // Assert
        File.Exists(path).Should().BeTrue();
    }

    [Fact]
    public void CreateFromText_WhenPathIsBlank_ThrowsArgumentException()
    {
        // Act
        var act = () => PdfHelper.CreateFromText(" ", ["x"]);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void CreateFromText_WhenParagraphsIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PdfHelper.CreateFromText(PathFor("x.pdf"), null!);

        // Assert
        act.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task ReadAllBytesAsync_WhenFileExists_ReturnsPdfBytes()
    {
        // Arrange
        var path = CreatePdf("read.pdf", "Hello");

        // Act
        var bytes = await PdfHelper.ReadAllBytesAsync(path);

        // Assert
        System.Text.Encoding.ASCII.GetString(bytes, 0, 5).Should().Be("%PDF-");
    }

    [Fact]
    public async Task ReadAllBytesAsync_WhenFileMissing_ThrowsFileNotFoundException()
    {
        // Act
        var act = () => PdfHelper.ReadAllBytesAsync(PathFor("missing.pdf"));

        // Assert
        await act.Should().ThrowAsync<FileNotFoundException>();
    }

    [Fact]
    public async Task WriteAllBytesAsync_WhenBytesProvided_RoundTripsContent()
    {
        // Arrange
        var source = CreatePdf("source.pdf", "Round trip");
        var bytes = await PdfHelper.ReadAllBytesAsync(source);
        var target = Path.Combine(_directory, "sub", "copy.pdf");

        // Act
        await PdfHelper.WriteAllBytesAsync(target, bytes);

        // Assert
        (await File.ReadAllBytesAsync(target)).Should().Equal(bytes);
        PdfHelper.ExtractText(target).Should().Contain("Round trip");
    }

    [Fact]
    public async Task WriteAllBytesAsync_WhenContentIsNull_ThrowsArgumentNullException()
    {
        // Act
        var act = () => PdfHelper.WriteAllBytesAsync(PathFor("x.pdf"), null!);

        // Assert
        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Fact]
    public void GetPageCount_WhenFileMissing_ThrowsFileNotFoundException()
    {
        // Act
        var act = () => PdfHelper.GetPageCount(PathFor("missing.pdf"));

        // Assert
        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void ExtractTextFromPage_WhenPageInRange_ReturnsThatPageText()
    {
        // Arrange
        var a = CreatePdf("a.pdf", "Alpha");
        var b = CreatePdf("b.pdf", "Beta");
        var merged = PathFor("merged.pdf");
        PdfHelper.Merge([a, b], merged);

        // Act
        var second = PdfHelper.ExtractTextFromPage(merged, 2);

        // Assert
        second.Should().Contain("Beta").And.NotContain("Alpha");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void ExtractTextFromPage_WhenPageOutOfRange_ThrowsArgumentOutOfRangeException(int page)
    {
        // Arrange
        var path = CreatePdf("one.pdf", "Only page");

        // Act
        var act = () => PdfHelper.ExtractTextFromPage(path, page);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void ExtractText_WhenMultiplePages_ReturnsAllPagesText()
    {
        // Arrange
        var merged = PathFor("multi.pdf");
        PdfHelper.Merge([CreatePdf("a.pdf", "Alpha"), CreatePdf("b.pdf", "Beta")], merged);

        // Act
        var text = PdfHelper.ExtractText(merged);

        // Assert
        text.Should().Contain("Alpha").And.Contain("Beta");
    }

    [Fact]
    public void Merge_WhenMultipleInputs_CombinesPagesInOrder()
    {
        // Arrange
        var merged = PathFor("merged.pdf");

        // Act
        PdfHelper.Merge([CreatePdf("a.pdf", "A"), CreatePdf("b.pdf", "B"), CreatePdf("c.pdf", "C")], merged);

        // Assert
        PdfHelper.GetPageCount(merged).Should().Be(3);
        PdfHelper.ExtractTextFromPage(merged, 3).Should().Contain("C");
    }

    [Fact]
    public void Merge_WhenNoInputs_ThrowsArgumentException()
    {
        // Act
        var act = () => PdfHelper.Merge([], PathFor("out.pdf"));

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Merge_WhenInputMissing_ThrowsFileNotFoundException()
    {
        // Act
        var act = () => PdfHelper.Merge([PathFor("nope.pdf")], PathFor("out.pdf"));

        // Assert
        act.Should().Throw<FileNotFoundException>();
    }

    [Fact]
    public void ExtractPages_WhenRangeValid_CreatesPdfWithOnlyThosePages()
    {
        // Arrange
        var merged = PathFor("merged.pdf");
        PdfHelper.Merge([CreatePdf("a.pdf", "A"), CreatePdf("b.pdf", "B"), CreatePdf("c.pdf", "C")], merged);
        var output = PathFor("part.pdf");

        // Act
        PdfHelper.ExtractPages(merged, output, 2, 3);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(2);
        PdfHelper.ExtractText(output).Should().Contain("B").And.Contain("C").And.NotContain("A");
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(2, 1)]
    [InlineData(1, 5)]
    public void ExtractPages_WhenRangeInvalid_ThrowsArgumentOutOfRangeException(int from, int to)
    {
        // Arrange
        var path = CreatePdf("one.pdf", "Only");

        // Act
        var act = () => PdfHelper.ExtractPages(path, PathFor("out.pdf"), from, to);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AddDataMatrix_WhenInputValid_AddsBarcodeToPage()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "Body text");
        var output = PathFor("out.pdf");

        // Act
        PdfHelper.AddDataMatrix(input, output, 1, "HELLO-123", 100, 200);

        // Assert
        PdfHelper.GetPageCount(output).Should().Be(1);
        PdfHelper.ExtractText(output).Should().Contain("Body text");
        using var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(output));
        var xObjects = pdf.GetPage(1).GetResources().GetResource(iText.Kernel.Pdf.PdfName.XObject);
        xObjects.Should().NotBeNull();
        xObjects!.KeySet().Should().NotBeEmpty();
    }

    [Fact]
    public void AddDataMatrix_WhenPageIsSecond_OnlyModifiesThatPage()
    {
        // Arrange
        var merged = PathFor("merged.pdf");
        PdfHelper.Merge([CreatePdf("a.pdf", "A"), CreatePdf("b.pdf", "B")], merged);
        var output = PathFor("out.pdf");

        // Act
        PdfHelper.AddDataMatrix(merged, output, 2, "DATA", 50, 50, 2f);

        // Assert
        using var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(output));
        pdf.GetPage(1).GetResources().GetResource(iText.Kernel.Pdf.PdfName.XObject).Should().BeNull();
        pdf.GetPage(2).GetResources().GetResource(iText.Kernel.Pdf.PdfName.XObject).Should().NotBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void AddDataMatrix_WhenPageOutOfRange_ThrowsArgumentOutOfRangeException(int page)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), page, "DATA", 10, 10);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AddDataMatrix_WhenModuleSizeNotPositive_ThrowsArgumentOutOfRangeException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), 1, "DATA", 10, 10, 0f);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void AddDataMatrix_WhenContentIsBlank_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, PathFor("out.pdf"), 1, " ", 10, 10);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddDataMatrix_WhenOutputEqualsInput_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.AddDataMatrix(input, input, 1, "DATA", 10, 10);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void AddDataMatrix_WhenInputMissing_ThrowsFileNotFoundException()
    {
        // Act
        var act = () => PdfHelper.AddDataMatrix(PathFor("nope.pdf"), PathFor("out.pdf"), 1, "DATA", 10, 10);

        // Assert
        act.Should().Throw<FileNotFoundException>();
    }

    private static bool PageHasXObjects(string path, int page)
    {
        using var pdf = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(path));
        var xObjects = pdf.GetPage(page).GetResources().GetResource(iText.Kernel.Pdf.PdfName.XObject);
        return xObjects is not null && xObjects.KeySet().Count > 0;
    }

    [Fact]
    public void RemoveDataMatrix_WhenBarcodePresent_RemovesItAndKeepsText()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "Body text");
        var withBarcode = PathFor("with.pdf");
        PdfHelper.AddDataMatrix(input, withBarcode, 1, "HELLO", 100, 200);
        var output = PathFor("without.pdf");

        // Act
        var removed = PdfHelper.RemoveDataMatrix(withBarcode, output, 1);

        // Assert
        removed.Should().Be(1);
        PageHasXObjects(output, 1).Should().BeFalse();
        PdfHelper.ExtractText(output).Should().Contain("Body text");
    }

    [Fact]
    public void RemoveDataMatrix_WhenNoBarcodePresent_ReturnsZero()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "Body text");

        // Act
        var removed = PdfHelper.RemoveDataMatrix(input, PathFor("out.pdf"), 1);

        // Assert
        removed.Should().Be(0);
        File.Exists(PathFor("out.pdf")).Should().BeTrue();
    }

    [Fact]
    public void RemoveDataMatrix_WhenMultipleBarcodesAndNoPosition_RemovesAll()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "Body");
        var one = PathFor("one.pdf");
        var two = PathFor("two.pdf");
        PdfHelper.AddDataMatrix(input, one, 1, "A", 50, 50);
        PdfHelper.AddDataMatrix(one, two, 1, "B", 300, 400);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(two, PathFor("out.pdf"), 1);

        // Assert
        removed.Should().Be(2);
        PageHasXObjects(PathFor("out.pdf"), 1).Should().BeFalse();
    }

    [Fact]
    public void RemoveDataMatrix_WhenPositionGiven_RemovesOnlyBarcodeAtThatPosition()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "Body");
        var one = PathFor("one.pdf");
        var two = PathFor("two.pdf");
        PdfHelper.AddDataMatrix(input, one, 1, "A", 50, 50);
        PdfHelper.AddDataMatrix(one, two, 1, "B", 300, 400);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(two, PathFor("out.pdf"), 1, 55, 55);

        // Assert
        removed.Should().Be(1);
        PageHasXObjects(PathFor("out.pdf"), 1).Should().BeTrue();
        PdfHelper.RemoveDataMatrix(PathFor("out.pdf"), PathFor("final.pdf"), 1, 305, 405).Should().Be(1);
    }

    [Fact]
    public void RemoveDataMatrix_WhenPositionMissesBarcode_RemovesNothing()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "Body");
        var withBarcode = PathFor("with.pdf");
        PdfHelper.AddDataMatrix(input, withBarcode, 1, "A", 50, 50);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(withBarcode, PathFor("out.pdf"), 1, 500, 700);

        // Assert
        removed.Should().Be(0);
        PageHasXObjects(PathFor("out.pdf"), 1).Should().BeTrue();
    }

    [Fact]
    public void RemoveDataMatrix_WhenBarcodeOnSecondPage_LeavesOtherPageUntouched()
    {
        // Arrange
        var merged = PathFor("merged.pdf");
        PdfHelper.Merge([CreatePdf("a.pdf", "A"), CreatePdf("b.pdf", "B")], merged);
        var stamped = PathFor("stamped.pdf");
        PdfHelper.AddDataMatrix(merged, stamped, 2, "DATA", 50, 50);

        // Act
        var removed = PdfHelper.RemoveDataMatrix(stamped, PathFor("out.pdf"), 2);

        // Assert
        removed.Should().Be(1);
        PageHasXObjects(PathFor("out.pdf"), 2).Should().BeFalse();
        PdfHelper.ExtractTextFromPage(PathFor("out.pdf"), 2).Should().Contain("B");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void RemoveDataMatrix_WhenPageOutOfRange_ThrowsArgumentOutOfRangeException(int page)
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.RemoveDataMatrix(input, PathFor("out.pdf"), page);

        // Assert
        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void RemoveDataMatrix_WhenOnlyOneCoordinateGiven_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.RemoveDataMatrix(input, PathFor("out.pdf"), 1, 10f);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveDataMatrix_WhenOutputEqualsInput_ThrowsArgumentException()
    {
        // Arrange
        var input = CreatePdf("in.pdf", "x");

        // Act
        var act = () => PdfHelper.RemoveDataMatrix(input, input, 1);

        // Assert
        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RemoveDataMatrix_WhenInputMissing_ThrowsFileNotFoundException()
    {
        // Act
        var act = () => PdfHelper.RemoveDataMatrix(PathFor("nope.pdf"), PathFor("out.pdf"), 1);

        // Assert
        act.Should().Throw<FileNotFoundException>();
    }
}
