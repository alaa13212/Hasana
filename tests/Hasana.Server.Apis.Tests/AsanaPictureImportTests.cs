using System.Net;
using Hasana.Application.Attachments;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The small copies of pictures that come from Asana.</summary>
[Collection<OrganisationTests>]
public sealed class AsanaPictureImportTests(PostgresContainer postgres) : AsanaImportTestsBase(postgres)
{
    [Fact]
    public async Task An_imported_picture_gets_a_small_copy_once_it_is_scanned()
    {
        Crawl.Asana.Files["3001"] = TestPictures.AsciiBmp;
        Crawl.Fill("1001", """[{"gid":"2001","name":"Sketch the hero","num_subtasks":0}]""");
        await Crawl.CrawlAsync();

        await Crawl.LoadEverythingAsync();

        long id = await UntilCopiedAsync();
        using HttpResponseMessage copy = await new AttachmentCalls(Workspace, Lead).Client.GetAsync(AttachmentRoutes.SmallCopyPathOf(id), Ct);
        Assert.Equal((HttpStatusCode.OK, "image/webp"), (copy.StatusCode, copy.Content.Headers.ContentType!.MediaType));
    }

    /// <summary>Lets the workers run until the imported picture has its small copy, and answers the picture's id.</summary>
    private async Task<long> UntilCopiedAsync()
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            await using HasanaDbContext db = Workspace.Server.OpenDatabase();
            Attachment picture = await db.Attachments.SingleAsync(file => file.Name == "hero.png", Ct);
            if (picture.HasSmallCopy)
                return picture.Id;

            Workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The imported picture got no small copy.");
        return 0;
    }
}
