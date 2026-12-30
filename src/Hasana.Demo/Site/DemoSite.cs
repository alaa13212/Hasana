using System.Globalization;
using System.Text;
using System.Threading.RateLimiting;
using Hasana.Application.Forms;
using Hasana.Application.SignIn;
using Hasana.Demo.Data;
using Hasana.Demo.Stores;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Demo.Site;

/// <summary>
///     The demo site's own pages, in front of the server: the page where a visitor chooses whom to sign in as, which takes the place
///     of the sign-in page, the page for backups and resets, and a bar on every other page that leads back to the choice.
/// </summary>
internal sealed class DemoSite(DemoSettings settings) : IStartupFilter, IDisposable
{
    public const string PATH = "/demo";
    public const string CODE_PATH = PATH + "/code";
    public const string SIGN_IN_PATH = PATH + "/sign-in";
    public const string MANAGE_PATH = PATH + "/manage";
    public const string MANAGE_CODE_PATH = MANAGE_PATH + "/code";
    public const string ACTION_PATH = MANAGE_PATH + "/action";
    public const string STYLE_PATH = PATH + "/demo.css";
    public const string SCRIPT_PATH = PATH + "/demo.js";

    /// <summary>The field that says the person was asked whether to replace the site's data, and agreed.</summary>
    public const string SURE = "sure";

    private const string HTML = "text/html";
    private const string BODY_END = "</body>";
    private const string TO = "to";
    private const string CODE = "code";
    private const string GONE = "gone";

    /// <summary>How many wrong codes the site takes in a minute, from everyone together.</summary>
    private const int CODES_A_MINUTE = 20;

    private readonly DemoAccess _access = new("hasana.demo", settings.AccessCode);
    private readonly DemoAccess _manageAccess = new("hasana.demo.manage", settings.ManageCode);
    private readonly DemoRequests _requests = new(settings);
    private readonly DemoDatabases _databases = new(settings);

    private readonly FixedWindowRateLimiter _codes = new(new FixedWindowRateLimiterOptions { PermitLimit = CODES_A_MINUTE, Window = TimeSpan.FromMinutes(1) });

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(ServeAsync);
        next(app);
    };

    public void Dispose() => _codes.Dispose();

    private Task ServeAsync(HttpContext http, RequestDelegate next)
    {
        if (http.Request.Path.StartsWithSegments(PATH))
            return ServeDemoAsync(http);

        bool isPage = HttpMethods.IsGet(http.Request.Method) && http.Request.Headers.Accept.ToString().Contains(HTML, StringComparison.OrdinalIgnoreCase);
        return isPage && !FormLink.TryRead(http.Request.Path, out _) ? ServePageAsync(http, next) : next(http);
    }

    /// <summary>Serves a page of the app with the demo bar on it, or sends a browser with no session to choose a person.</summary>
    private static async Task ServePageAsync(HttpContext http, RequestDelegate next)
    {
        AuthenticateResult session = await http.AuthenticateAsync();
        if (!session.Succeeded)
        {
            http.Response.Redirect(PATH + QueryString.Create(TO, http.Request.Path + http.Request.QueryString));
            return;
        }

        http.Request.Headers.AcceptEncoding = default;
        Stream browser = http.Response.Body;
        using MemoryStream held = new();
        http.Response.Body = held;
        try
        {
            await next(http);
        }
        finally
        {
            http.Response.Body = browser;
        }

        if (http.Response.ContentType?.StartsWith(HTML, StringComparison.OrdinalIgnoreCase) == true)
        {
            string page = Encoding.UTF8.GetString(held.GetBuffer(), 0, (int)held.Length).Replace(BODY_END, $"<script src=\"{SCRIPT_PATH}\" defer></script>{BODY_END}", StringComparison.Ordinal);
            http.Response.ContentLength = null;
            await http.Response.WriteAsync(page, http.RequestAborted);
            return;
        }

        held.Position = 0;
        await held.CopyToAsync(browser, http.RequestAborted);
    }

    private Task ServeDemoAsync(HttpContext http)
    {
        http.Response.Headers.CacheControl = "no-store";
        http.Response.Headers.XFrameOptions = "DENY";
        http.Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
        string path = http.Request.Path.Value!.TrimEnd('/');
        return (http.Request.Method, path) switch
        {
            ("GET", STYLE_PATH) => SendAsync(http, new Reply("text/css; charset=utf-8", DemoPages.Resource("demo.css"))),
            ("GET", SCRIPT_PATH) => SendAsync(http, new Reply("text/javascript; charset=utf-8", DemoPages.Resource("demo.js"))),
            ("GET", PATH) => ShowPeopleAsync(http),
            ("POST", CODE_PATH) => TakeCodeAsync(http, _access),
            ("POST", SIGN_IN_PATH) => SignInAsync(http),
            ("GET", MANAGE_PATH) when settings.ManageCode is not null => ShowManageAsync(http),
            ("POST", MANAGE_CODE_PATH) when settings.ManageCode is not null => TakeCodeAsync(http, _manageAccess),
            ("POST", ACTION_PATH) when settings.ManageCode is not null => ActAsync(http),
            _ => RefuseAsync(http, StatusCodes.Status404NotFound),
        };
    }

    private async Task ShowPeopleAsync(HttpContext http)
    {
        string to = LocalOr(http.Request.Query[TO], string.Empty);
        string given = http.Request.Query[CODE].ToString();
        if (given.Length > 0 && TryTakeCode(http, new GivenCode(_access, given)))
        {
            http.Response.Redirect(PATH);
            return;
        }

        if (!_access.IsOpenTo(http))
        {
            await SendPageAsync(http, DemoPages.Code(new CodeQuestion(CODE_PATH, "Enter the access code you were given.", to, given.Length > 0 || http.Request.Query.ContainsKey("wrong"))));
            return;
        }

        HasanaDbContext db = http.RequestServices.GetRequiredService<HasanaDbContext>();
        string organisation = await db.Organisations.Select(item => item.Name).SingleAsync(http.RequestAborted);
        List<Person> people = await db.People.AsNoTracking().Where(person => person.DeactivatedAt == null).OrderBy(person => person.Id).ToListAsync(http.RequestAborted);
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().Include(membership => membership.Team).ToListAsync(http.RequestAborted);
        DemoData data = await DemoData.ReadAsync(settings.DataPath, http.RequestAborted);
        await SendPageAsync(http, DemoPages.People(new PeopleChoice(organisation, people, memberships, data, to) { HasManage = settings.ManageCode is not null }));
    }

    private async Task SignInAsync(HttpContext http)
    {
        if (!_access.IsOpenTo(http))
        {
            http.Response.Redirect(PATH);
            return;
        }

        IFormCollection form = await http.Request.ReadFormAsync(http.RequestAborted);
        long id = long.TryParse(form["person"], CultureInfo.InvariantCulture, out long given) ? given : 0;
        HasanaDbContext db = http.RequestServices.GetRequiredService<HasanaDbContext>();
        if (await db.People.SingleOrDefaultAsync(person => person.Id == id && person.DeactivatedAt == null, http.RequestAborted) is not { } chosen)
        {
            http.Response.Redirect(PATH);
            return;
        }

        ICurrentSession session = http.RequestServices.GetRequiredService<ICurrentSession>();
        await session.StartAsync(SignedInPerson.From(chosen), new SessionSignIn(SignInMethod.Password, chosen.SessionVersion));
        http.Response.Redirect(LocalOr(form[TO], "/"));
    }

    private async Task ShowManageAsync(HttpContext http)
    {
        if (!_manageAccess.IsOpenTo(http))
        {
            await SendPageAsync(http, DemoPages.Code(new CodeQuestion(MANAGE_CODE_PATH, "Enter the manage code to back up, restore or reset the demo.", string.Empty, http.Request.Query.ContainsKey("wrong"))));
            return;
        }

        IReadOnlyList<string> backups = await _databases.ListAsync(DemoKeeper.BACKUP_PREFIX, http.RequestAborted);
        await SendPageAsync(http, DemoPages.Manage(backups.Reverse().ToList(), http.Request.Query.ContainsKey(GONE)));
    }

    private async Task ActAsync(HttpContext http)
    {
        if (!_manageAccess.IsOpenTo(http))
        {
            http.Response.Redirect(MANAGE_PATH);
            return;
        }

        IFormCollection form = await http.Request.ReadFormAsync(http.RequestAborted);
        if (!DemoAction.TryReadKind(form["kind"], out DemoActionKind kind))
        {
            await RefuseAsync(http, StatusCodes.Status400BadRequest);
            return;
        }

        DemoAction action = new(kind, form["name"].ToString());
        if (kind == DemoActionKind.Restore && !(await _databases.ListAsync(DemoKeeper.BACKUP_PREFIX, http.RequestAborted)).Contains(action.Name))
        {
            http.Response.Redirect(MANAGE_PATH + QueryString.Create(GONE, "1"));
            return;
        }

        if (kind != DemoActionKind.Backup && !form.ContainsKey(SURE))
        {
            await SendPageAsync(http, DemoPages.Confirm(action));
            return;
        }

        await _requests.AskAsync(action, http.RequestAborted);
        await SendPageAsync(http, DemoPages.Working(kind));
    }

    private async Task TakeCodeAsync(HttpContext http, DemoAccess access)
    {
        IFormCollection form = await http.Request.ReadFormAsync(http.RequestAborted);
        string page = access == _access ? PATH : MANAGE_PATH;
        string to = LocalOr(form[TO], string.Empty);
        QueryString query = to.Length == 0 ? QueryString.Empty : QueryString.Create(TO, to);
        http.Response.Redirect(page + (TryTakeCode(http, new GivenCode(access, form[CODE].ToString())) ? query : query.Add("wrong", "1")));
    }

    private bool TryTakeCode(HttpContext http, GivenCode given)
    {
        using RateLimitLease lease = _codes.AttemptAcquire();
        return lease.IsAcquired && given.Access.TryOpen(http, given.Code);
    }

    /// <summary><paramref name="address" /> when it is a path on this site, else <paramref name="other" />.</summary>
    private static string LocalOr(string? address, string other) =>
        address is ['/', ..] and not ['/', '/' or '\\', ..] && !address.Any(char.IsControl) ? address : other;

    private static Task SendPageAsync(HttpContext http, string page) => SendAsync(http, new Reply("text/html; charset=utf-8", page));

    private static Task SendAsync(HttpContext http, Reply reply)
    {
        http.Response.ContentType = reply.Type;
        return http.Response.WriteAsync(reply.Text, http.RequestAborted);
    }

    private static Task RefuseAsync(HttpContext http, int status)
    {
        http.Response.StatusCode = status;
        return Task.CompletedTask;
    }

    private readonly record struct GivenCode(DemoAccess Access, string Code);

    private readonly record struct Reply(string Type, string Text);
}
