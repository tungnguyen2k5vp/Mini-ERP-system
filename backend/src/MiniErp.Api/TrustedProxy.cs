using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace MiniErp.Api;

internal static class TrustedProxy
{
    public static void Configure(IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<ForwardedHeadersOptions>(options =>
        {
            var proxies = configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
            var networks = configuration.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [];
            options.ForwardedHeaders = ForwardedHeaders.None;
            if (proxies.Length + networks.Length == 0) return;
            var addresses = proxies.Select(value => IPAddress.TryParse(value, out var ip) ? ip :
                throw new InvalidOperationException("ReverseProxy:KnownProxies must contain IP addresses.")).ToArray();
            var ranges = networks.Select(value => System.Net.IPNetwork.TryParse(value, out var range) && range.PrefixLength > 0 ? range :
                throw new InvalidOperationException("ReverseProxy:KnownNetworks must contain explicit CIDRs with a nonzero prefix.")).ToArray();
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            options.RequireHeaderSymmetry = true;
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var address in addresses) options.KnownProxies.Add(address);
            foreach (var range in ranges) options.KnownIPNetworks.Add(range);
        });
    }
}
