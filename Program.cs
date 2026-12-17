using pdfpoc;

var outputDirectory = Path.Combine(AppContext.BaseDirectory, "output");
var first = Path.Combine(outputDirectory, "first.pdf");
var second = Path.Combine(outputDirectory, "second.pdf");
var merged = Path.Combine(outputDirectory, "merged.pdf");

PdfHelper.CreateFromText(first, ["Hello from pdfpoc.", "This is the first document."]);
PdfHelper.CreateFromText(second, ["This is the second document."]);
PdfHelper.Merge([first, second], merged);

Console.WriteLine($"Merged PDF: {merged}");
Console.WriteLine($"Pages: {PdfHelper.GetPageCount(merged)}");
Console.WriteLine("Text:");
Console.WriteLine(PdfHelper.ExtractText(merged));
