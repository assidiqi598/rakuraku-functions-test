using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using System.Text;
using System.Security.Claims;

namespace rakuraku_functions.Tests.Helpers;
public class TestHttpRequestData : HttpRequestData
{
    private readonly MemoryStream _body;

    public TestHttpRequestData(FunctionContext functionContext, string url, string bodyText = "", string method = "POST")
        : base(functionContext)
    {
        Url = new Uri(url);
        _body = new MemoryStream(Encoding.UTF8.GetBytes(bodyText));
        _body.Position = 0;
        Headers = [];
        Method = method;
    }

    public override Stream Body => _body;
    public override HttpHeadersCollection Headers { get; }
    public override IReadOnlyCollection<IHttpCookie> Cookies => [];
    public override Uri Url { get; }
    public override IEnumerable<ClaimsIdentity> Identities => [];
    public override string Method { get; }
    public override HttpResponseData CreateResponse()
    {
        return new TestHttpResponseData(FunctionContext);
    }
}
