using System.Text;
using iText.Barcodes;
using iText.IO.Source;
using iText.Kernel.Colors;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;
using iText.Kernel.Pdf.Canvas.Parser.Util;
using iText.Kernel.Utils;
using iText.Layout;
using iText.Layout.Element;

namespace pdfpoc;

/// <summary>
/// Utility functions for reading, writing and manipulating PDF files using iText.
/// </summary>
public static class PdfHelper
{
    // Private-use key written on every barcode XObject created by AddDataMatrix so it can be found again.
    private static readonly PdfName BarcodeMarkerKey = new("PdfPocBarcode");
    private static readonly PdfName BarcodeMarkerDataMatrix = new("DataMatrix");

    /// <summary>Reads a PDF file fully into memory.</summary>
    public static async Task<byte[]> ReadAllBytesAsync(string path, CancellationToken cancellationToken = default)
    {
        EnsureFileExists(path);
        return await File.ReadAllBytesAsync(path, cancellationToken);
    }

    /// <summary>Writes PDF bytes to a file, creating the target directory if needed.</summary>
    public static async Task WriteAllBytesAsync(
        string path,
        byte[] content,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(content);

        EnsureDirectoryExists(path);
        await File.WriteAllBytesAsync(path, content, cancellationToken);
    }

    /// <summary>Returns the number of pages in a PDF file.</summary>
    public static int GetPageCount(string path)
    {
        EnsureFileExists(path);

        using var pdf = new PdfDocument(new PdfReader(path));
        return pdf.GetNumberOfPages();
    }

    /// <summary>Extracts the text of a single page (1-based page number).</summary>
    public static string ExtractTextFromPage(string path, int pageNumber)
    {
        EnsureFileExists(path);

        using var pdf = new PdfDocument(new PdfReader(path));
        if (pageNumber < 1 || pageNumber > pdf.GetNumberOfPages())
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageNumber),
                pageNumber,
                $"Page number must be between 1 and {pdf.GetNumberOfPages()}.");
        }

        return ExtractPageText(pdf, pageNumber);
    }

    /// <summary>Extracts the text of every page, separated by a blank line.</summary>
    public static string ExtractText(string path)
    {
        EnsureFileExists(path);

        using var pdf = new PdfDocument(new PdfReader(path));
        var builder = new StringBuilder();
        for (var page = 1; page <= pdf.GetNumberOfPages(); page++)
        {
            if (page > 1)
            {
                builder.AppendLine().AppendLine();
            }

            builder.Append(ExtractPageText(pdf, page));
        }

        return builder.ToString();
    }

    /// <summary>Creates a new PDF file with one paragraph per supplied line of text.</summary>
    public static void CreateFromText(string path, IEnumerable<string> paragraphs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(paragraphs);

        EnsureDirectoryExists(path);

        using var pdf = new PdfDocument(new PdfWriter(path));
        using var document = new Document(pdf);
        foreach (var text in paragraphs)
        {
            document.Add(new Paragraph(text));
        }
    }

    /// <summary>Merges several PDF files, in order, into a single output file.</summary>
    public static void Merge(IEnumerable<string> inputPaths, string outputPath)
    {
        ArgumentNullException.ThrowIfNull(inputPaths);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var inputs = inputPaths.ToList();
        if (inputs.Count == 0)
        {
            throw new ArgumentException("At least one input file is required.", nameof(inputPaths));
        }

        inputs.ForEach(EnsureFileExists);
        if (inputs.Any(input => IsSameFile(input, outputPath)))
        {
            throw new ArgumentException("Output path must differ from every input path.", nameof(outputPath));
        }

        EnsureDirectoryExists(outputPath);

        using var output = new PdfDocument(new PdfWriter(outputPath));
        var merger = new PdfMerger(output);
        foreach (var input in inputs)
        {
            using var source = new PdfDocument(new PdfReader(input));
            merger.Merge(source, 1, source.GetNumberOfPages());
        }
    }

    /// <summary>Copies an inclusive 1-based page range from one PDF into a new PDF file.</summary>
    public static void ExtractPages(string inputPath, string outputPath, int fromPage, int toPage)
    {
        EnsureFileExists(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        if (IsSameFile(inputPath, outputPath))
        {
            throw new ArgumentException("Output path must differ from the input path.", nameof(outputPath));
        }

        using var source = new PdfDocument(new PdfReader(inputPath));
        if (fromPage < 1 || toPage < fromPage || toPage > source.GetNumberOfPages())
        {
            throw new ArgumentOutOfRangeException(
                nameof(fromPage),
                $"Page range {fromPage}-{toPage} is invalid for a document with {source.GetNumberOfPages()} pages.");
        }

        EnsureDirectoryExists(outputPath);

        using var output = new PdfDocument(new PdfWriter(outputPath));
        new PdfMerger(output).Merge(source, fromPage, toPage);
    }

    /// <summary>
    /// Stamps a DataMatrix barcode onto a page of an existing PDF and saves the result to a new file.
    /// </summary>
    /// <param name="inputPath">Source PDF.</param>
    /// <param name="outputPath">Destination PDF; must differ from <paramref name="inputPath"/>.</param>
    /// <param name="pageNumber">1-based page number.</param>
    /// <param name="content">Text to encode in the barcode.</param>
    /// <param name="x">Horizontal position of the barcode's lower-left corner, in points from the page's left edge.</param>
    /// <param name="y">Vertical position of the barcode's lower-left corner, in points from the page's bottom edge.</param>
    /// <param name="moduleSize">Size of one barcode module (square), in points.</param>
    public static void AddDataMatrix(
        string inputPath,
        string outputPath,
        int pageNumber,
        string content,
        float x,
        float y,
        float moduleSize = 3f)
    {
        EnsureFileExists(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(content);

        if (!float.IsFinite(moduleSize) || moduleSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(moduleSize), moduleSize, "Module size must be a positive, finite number.");
        }

        if (IsSameFile(inputPath, outputPath))
        {
            throw new ArgumentException("Output path must differ from the input path.", nameof(outputPath));
        }

        EnsureDirectoryExists(outputPath);

        using var pdf = new PdfDocument(new PdfReader(inputPath), new PdfWriter(outputPath));
        if (pageNumber < 1 || pageNumber > pdf.GetNumberOfPages())
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageNumber),
                pageNumber,
                $"Page number must be between 1 and {pdf.GetNumberOfPages()}.");
        }

        var barcode = new BarcodeDataMatrix();
        var result = barcode.SetCode(content);
        if (result != BarcodeDataMatrix.DM_NO_ERROR)
        {
            throw new ArgumentException($"Content cannot be encoded as a DataMatrix (error code {result}).", nameof(content));
        }

        var form = barcode.CreateFormXObject(ColorConstants.BLACK, moduleSize, pdf);
        form.GetPdfObject().Put(BarcodeMarkerKey, BarcodeMarkerDataMatrix);
        new PdfCanvas(pdf.GetPage(pageNumber)).AddXObjectAt(form, x, y);
    }

    /// <summary>
    /// Removes DataMatrix barcodes that were added with <see cref="AddDataMatrix"/> from a page and saves the
    /// result to a new file. Barcodes from other sources cannot be recognised and are left untouched.
    /// </summary>
    /// <param name="inputPath">Source PDF.</param>
    /// <param name="outputPath">Destination PDF; must differ from <paramref name="inputPath"/>.</param>
    /// <param name="pageNumber">1-based page number.</param>
    /// <param name="x">
    /// Optional horizontal position, in points. Together with <paramref name="y"/> it selects only the
    /// barcode(s) covering that point. When both are omitted every DataMatrix barcode on the page is removed.
    /// </param>
    /// <param name="y">Optional vertical position, in points. See <paramref name="x"/>.</param>
    /// <returns>The number of barcodes removed.</returns>
    public static int RemoveDataMatrix(
        string inputPath,
        string outputPath,
        int pageNumber,
        float? x = null,
        float? y = null)
    {
        EnsureFileExists(inputPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        if (x.HasValue != y.HasValue)
        {
            throw new ArgumentException("Specify both x and y, or neither.", x.HasValue ? nameof(y) : nameof(x));
        }

        if (IsSameFile(inputPath, outputPath))
        {
            throw new ArgumentException("Output path must differ from the input path.", nameof(outputPath));
        }

        EnsureDirectoryExists(outputPath);

        using var pdf = new PdfDocument(new PdfReader(inputPath), new PdfWriter(outputPath));
        if (pageNumber < 1 || pageNumber > pdf.GetNumberOfPages())
        {
            throw new ArgumentOutOfRangeException(
                nameof(pageNumber),
                pageNumber,
                $"Page number must be between 1 and {pdf.GetNumberOfPages()}.");
        }

        var page = pdf.GetPage(pageNumber);
        var resources = page.GetResources();
        var xObjects = resources.GetResource(PdfName.XObject);
        if (xObjects is null)
        {
            return 0;
        }

        var content = page.GetContentBytes();
        var statements = ParseContentStream(content, resources);
        var removals = new List<(int Start, int End)>();
        var removedPerName = new Dictionary<PdfName, int>();

        for (var i = 0; i < statements.Count; i++)
        {
            var statement = statements[i];
            if (statement.Operator != "Do" || statement.Operands[0] is not PdfName name)
            {
                continue;
            }

            if (xObjects.GetAsStream(name) is not { } form
                || !BarcodeMarkerDataMatrix.Equals(form.GetAsName(BarcodeMarkerKey)))
            {
                continue;
            }

            // AddDataMatrix draws as "q 1 0 0 1 x y cm /Name Do Q"; remove the whole group when it is intact.
            var wrapped = i >= 2 && i + 1 < statements.Count
                && statements[i - 2].Operator == "q"
                && statements[i - 1].Operator == "cm"
                && statements[i + 1].Operator == "Q";

            if (x.HasValue && y.HasValue && !CoversPoint(form, wrapped ? statements[i - 1] : null, x.Value, y.Value))
            {
                continue;
            }

            removals.Add(wrapped
                ? (statements[i - 2].Start, statements[i + 1].End)
                : (statement.Start, statement.End));
            removedPerName[name] = removedPerName.GetValueOrDefault(name) + 1;
        }

        if (removals.Count == 0)
        {
            return 0;
        }

        using var rebuilt = new MemoryStream();
        var position = 0;
        foreach (var (start, end) in removals.OrderBy(r => r.Start))
        {
            rebuilt.Write(content, position, start - position);
            position = end;
        }

        rebuilt.Write(content, position, content.Length - position);

        page.GetContentStream(0).SetData(rebuilt.ToArray());
        for (var i = 1; i < page.GetContentStreamCount(); i++)
        {
            page.GetContentStream(i).SetData([]);
        }

        // Drop resources that are no longer drawn anywhere on the page.
        foreach (var (name, removedCount) in removedPerName)
        {
            var totalCount = statements.Count(
                st => st.Operator == "Do" && st.Operands[0] is PdfName n && n.Equals(name));
            if (removedCount == totalCount)
            {
                xObjects.Remove(name);
            }
        }

        return removals.Count;
    }

    private sealed record ContentStatement(string Operator, IReadOnlyList<PdfObject> Operands, int Start, int End);

    private static List<ContentStatement> ParseContentStream(byte[] content, PdfResources resources)
    {
        var tokenizer = new PdfTokenizer(new RandomAccessFileOrArray(new RandomAccessSourceFactory().CreateSource(content)));
        var parser = new PdfCanvasParser(tokenizer, resources);
        var statements = new List<ContentStatement>();
        var operands = new List<PdfObject>();
        var start = 0;

        while (parser.Parse(operands).Count > 0)
        {
            var op = operands[^1].ToString() ?? string.Empty;
            if (op == "BI")
            {
                InlineImageParsingUtils.Parse(parser, resources.GetResource(PdfName.ColorSpace));
            }

            var end = (int)tokenizer.GetPosition();
            statements.Add(new ContentStatement(op, operands.Take(operands.Count - 1).ToList(), start, end));
            start = end;
        }

        return statements;
    }

    private static bool CoversPoint(PdfStream form, ContentStatement? cm, float x, float y)
    {
        if (cm is null || cm.Operands.Count != 6 || form.GetAsArray(PdfName.BBox) is not { } bbox)
        {
            return false;
        }

        var m = cm.Operands.Select(o => ((PdfNumber)o).FloatValue()).ToArray();
        var left = m[4] + (m[0] * bbox.GetAsNumber(0).FloatValue());
        var bottom = m[5] + (m[3] * bbox.GetAsNumber(1).FloatValue());
        var right = m[4] + (m[0] * bbox.GetAsNumber(2).FloatValue());
        var top = m[5] + (m[3] * bbox.GetAsNumber(3).FloatValue());

        return x >= Math.Min(left, right) && x <= Math.Max(left, right)
            && y >= Math.Min(bottom, top) && y <= Math.Max(bottom, top);
    }

    private static string ExtractPageText(PdfDocument pdf, int pageNumber) =>
        PdfTextExtractor.GetTextFromPage(pdf.GetPage(pageNumber), new LocationTextExtractionStrategy());

    private static bool IsSameFile(string first, string second) =>
        string.Equals(
            Path.GetFullPath(first),
            Path.GetFullPath(second),
            OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal);

    private static void EnsureFileExists(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("PDF file not found.", path);
        }
    }

    private static void EnsureDirectoryExists(string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
