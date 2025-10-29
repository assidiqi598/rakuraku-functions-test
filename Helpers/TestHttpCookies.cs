using Microsoft.Azure.Functions.Worker.Http;

namespace rakuraku_functions.Tests.Helpers;

public class TestHttpCookies : HttpCookies
{
    private readonly List<IHttpCookie> _cookies = [];

    public override void Append(IHttpCookie cookie) => _cookies.Add(cookie);

    public override void Append(string name, string value) => _cookies.Add(new HttpCookie(name, value));

    public override IHttpCookie CreateNew()
    {
        return new HttpCookie("name", "value");
    }

    public IReadOnlyList<IHttpCookie> Items => _cookies.AsReadOnly();
}