using System.IO.Compression;
using Xunit;
using Message = Independentsoft.Msg.Message;
using PstFile = Independentsoft.Pst.PstFile;

/// <summary>
/// A recurring appointment with one edited occurrence stores that occurrence as an embedded
/// message attachment. Saving the embedded message and parsing the saved bytes again should
/// give back the same occurrence.
///
/// These tests assert the correct behaviour, so they fail while the bug exists:
///   2.0.340: parsing the saved bytes runs out of memory.
///   2.0.200: parsing succeeds, but the message class, times and named properties are lost.
/// </summary>
public class EmbeddedOccurrenceTests(ITestOutputHelper output)
{
    // The edited occurrence in both input files (moved to 14:00-14:30 US Eastern).
    const string OccurrenceMessageClass = "IPM.OLE.CLASS.{00061055-0000-0000-C000-000000000046}";
    static readonly DateTime OccurrenceStartUtc = new(2026, 12, 10, 19, 0, 0, DateTimeKind.Utc);
    static readonly DateTime OccurrenceEndUtc = new(2026, 12, 10, 19, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Msg_file_edited_occurrence_survives_save_and_reparse()
    {
        var parent = new Message(ReadFromZip("Recurrence Test.msg"));

        AssertEmbeddedOccurrenceRoundTrips(parent);
    }

    [Fact]
    public void Pst_item_edited_occurrence_survives_save_and_reparse()
    {
        using var pst = new PstFile(ReadFromZip("oom-issue.pst"));
        var folder = pst.Root.GetFolders(true).Single(f => f.DisplayName == "Test Calendar");
        var item = Assert.Single(folder.GetItems());

        AssertEmbeddedOccurrenceRoundTrips(item.GetMessageFile());
    }

    void AssertEmbeddedOccurrenceRoundTrips(Message parent)
    {
        output.WriteLine($"Independentsoft.Pst {typeof(Message).Assembly.GetName().Version}");
        output.WriteLine($"Parent:     {Describe(parent)}");

        var embedded = Assert.Single(parent.Attachments, a => a.EmbeddedMessage != null).EmbeddedMessage;
        output.WriteLine($"Embedded:   {Describe(embedded)}");

        using var stream = new MemoryStream();
        embedded.Save(stream);
        stream.Position = 0;
        output.WriteLine($"Saved embedded message: {stream.Length:N0} bytes");

        Message reparsed;
        try
        {
            reparsed = new Message(stream);
        }
        catch (OutOfMemoryException ex)
        {
            Assert.Fail($"new Message(stream) ran out of memory parsing the {stream.Length:N0}-byte embedded message " +
                        $"(GC heap is capped at 1 GB in the .csproj). Library stack:\n{ex.StackTrace}");
            throw;
        }
        output.WriteLine($"Re-parsed:  {Describe(reparsed)}");

        Assert.Multiple(
            () => Assert.Equal(OccurrenceMessageClass, reparsed.MessageClass),
            () => Assert.Equal(OccurrenceStartUtc, Utc(reparsed.AppointmentStartTime)),
            () => Assert.Equal(OccurrenceEndUtc, Utc(reparsed.AppointmentEndTime)),
            () => Assert.NotEmpty(reparsed.ExtendedProperties));
    }

    static string Describe(Message m) =>
        $"class={m.MessageClass}, start={Utc(m.AppointmentStartTime):u}, " +
        $"end={Utc(m.AppointmentEndTime):u}, named props={m.ExtendedProperties.Count}";

    // The library returns real times as DateTimeKind.Local and missing ones as Unspecified 0001-01-01.
    static DateTime Utc(DateTime d) => d.Kind == DateTimeKind.Local ? d.ToUniversalTime() : d;

    // The input files are read straight out of data/oom-issue.zip, as the reporter supplied them.
    static MemoryStream ReadFromZip(string name)
    {
        using var zip = ZipFile.OpenRead(Path.Combine(AppContext.BaseDirectory, "data", "oom-issue.zip"));
        using var entry = zip.GetEntry($"oom-issue/{name}")!.Open();
        var stream = new MemoryStream();
        entry.CopyTo(stream);
        stream.Position = 0;
        return stream;
    }
}
