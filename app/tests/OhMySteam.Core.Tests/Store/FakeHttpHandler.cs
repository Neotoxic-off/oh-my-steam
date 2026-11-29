using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace OhMySteam.Core.Tests.Store;

/// <summary>Serves canned responses by exact URL and records every requested URL; unknown URLs get 404.</summary>
public sealed class FakeHttpHandler : HttpMessageHandler
{
    private readonly Dictionary<string, Func<HttpResponseMessage>> _routes = new(StringComparer.Ordinal);
    private readonly List<string> _requests = [];

    public IReadOnlyList<string> Requests => _requests;

    public FakeHttpHandler Serve(string address, byte[] body, bool declareLength = true)
    {
        _routes[address] = () =>
        {
            ByteArrayContent content = new ByteArrayContent(body);
            if (!declareLength)
            {
                content.Headers.ContentLength = null;
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        };
        return this;
    }

    public FakeHttpHandler Fail(string address, Exception exception)
    {
        _routes[address] = () => throw exception;
        return this;
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        string url = request.RequestUri?.AbsoluteUri ?? string.Empty;
        _requests.Add(url);
        Func<HttpResponseMessage> route = _routes.GetValueOrDefault(url, NotFound);
        return Task.FromResult(route());
    }

    private static HttpResponseMessage NotFound() => new(HttpStatusCode.NotFound);
}
