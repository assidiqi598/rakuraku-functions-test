using System.Net;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;

namespace rakuraku_functions.Tests.Helpers;
public class TestHttpResponseData : HttpResponseData
{
    private readonly MemoryStream _body = new();

    public TestHttpResponseData(FunctionContext functionContext, HttpStatusCode status = HttpStatusCode.OK) : base(functionContext)
    {
        StatusCode = status;
        Body = _body;
        Headers = new HttpHeadersCollection();
        Cookies = new TestHttpCookies();
    }

    public override Stream Body { get; set; }

    public override HttpHeadersCollection Headers { get; set; }

    public override HttpStatusCode StatusCode { get; set; }

    public override HttpCookies Cookies { get; } = new TestHttpCookies();
}