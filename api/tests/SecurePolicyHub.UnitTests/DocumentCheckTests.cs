using SecurePolicyHub.Application.Claims;
using SecurePolicyHub.Domain;

namespace SecurePolicyHub.UnitTests;

public class DocumentCheckTests
{
    private static readonly byte[] Pdf = "%PDF-1.7 hello"u8.ToArray();
    private static readonly byte[] Exe = "MZ\u0090\0"u8.ToArray();
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0];

    [Fact]
    public void The_type_comes_from_the_content()
    {
        Assert.Equal("application/pdf", DocumentCheck.Check("report.PDF", Pdf).ContentType);
        Assert.Equal("image/png", DocumentCheck.Check("photo.png", Png).ContentType);
        Assert.Equal("image/jpeg", DocumentCheck.Check("photo.jpeg", [0xFF, 0xD8, 0xFF, 0xE0]).ContentType);
    }

    [Fact]
    public void Content_that_does_not_match_the_name_is_refused()
    {
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("invoice.pdf", Exe));
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("invoice.pdf", Png));
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("invoice.exe", Pdf));
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("invoice.pdf.exe", Pdf));
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("page.html", "<script>"u8.ToArray()));
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("invoice", Pdf));
    }

    [Fact]
    public void Empty_and_oversized_files_are_refused()
    {
        var large = new byte[DocumentCheck.MaxBytes + 1];
        Pdf.CopyTo(large, 0);

        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("a.pdf", []));
        Assert.Throws<RuleViolationException>(() => DocumentCheck.Check("a.pdf", large));
        Assert.Equal(DocumentCheck.MaxBytes, DocumentCheck.Check("a.pdf", large[..^1]).Content.Length);
    }

    [Theory]
    [InlineData("../../etc/passwd.pdf", "passwd.pdf")]
    [InlineData("C:\\Windows\\evil.pdf", "evil.pdf")]
    [InlineData("bad\r\nname\".pdf", "badname.pdf")]
    [InlineData("<script>.pdf", "script.pdf")]
    public void Only_a_harmless_part_of_the_name_is_kept(string sent, string kept) =>
        Assert.Equal(kept, DocumentCheck.Check(sent, Pdf).FileName);

    [Fact]
    public void A_long_name_is_shortened_and_keeps_its_ending()
    {
        var name = DocumentCheck.Check(new string('a', 500) + ".pdf", Pdf).FileName;

        Assert.Equal(100, name.Length);
        Assert.EndsWith(".pdf", name);
    }
}
