using KontroXXL.Core.Logging;
using KontroXXL.Shared.Configuration;
using KontroXXL.Shared.Nas;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace KontroXXL.Shared.Tests;

public sealed class TruenasRpcClientTests : IDisposable
{
    readonly FakeTrueNas _nas = new();
    readonly CapturingLog _log = new();
    DateTime _now = new(2026, 12, 4, 0, 0, 0, DateTimeKind.Utc);
    readonly TruenasRpcClient _client;

    public TruenasRpcClientTests()
    {
        _client = new TruenasRpcClient(() => "nas", _log, new TruenasRpcOptions
        {
            Endpoint = _ => _nas.Uri,
            Clock = () => _now,
            FirstSampleTimeout = TimeSpan.FromMilliseconds(500),
        });
        _client.SetApiKey(_nas.ValidKey);
    }

    public void Dispose() { _client.Dispose(); _nas.Dispose(); }

    static async Task Until(Func<bool> condition)
    {
        for (int i = 0; i < 200 && !condition(); i++) await Task.Delay(10);
        Assert.True(condition(), "beklenen durum olusmadi");
    }

    [Fact]
    public async Task Poll_logs_in_and_maps_snapshot()
    {
        var snap = await _client.PollAsync();

        Assert.NotNull(snap);
        Assert.Equal("auth.login_with_api_key", _nas.Calls.First().Method);
        Assert.Equal(42, snap.Cpu);
        Assert.Equal(61, snap.Temp);
        Assert.Equal(100.0, snap.Rx, 3);   // 12.5 MB/s = 100 Mbps
        Assert.Equal(20.0, snap.Tx, 3);
        Assert.Equal(1.5, snap.Load);
        Assert.Equal("1d 1h 1m", snap.Uptime);
        Assert.Equal($"{24.0:0.0}/{32.0:0.0}GB", snap.Memory);
        Assert.Equal(25, (int)snap.Pools[0]["used"]);
        Assert.Equal(1, snap.AlertCount);
        Assert.Equal("a1", TruenasClient.ToNasAlerts(snap.Alerts)[0].Id);
        Assert.Equal("cifs", (string)snap.Services[0]["service"]);
    }

    [Fact]
    public async Task Subscribes_realtime_with_interval_and_change_events()
    {
        await _client.PollAsync();

        var names = _nas.Calls.Where(c => c.Method == "core.subscribe").Select(c => (string)c.Params[0]).ToList();
        Assert.Contains("reporting.realtime:{\"interval\":5}", names);
        Assert.Contains("alert.list", names);
        Assert.Contains("service.query", names);
        Assert.Contains("pool.query", names);
    }

    [Fact]
    public async Task Repeated_polls_reuse_one_connection_and_send_no_requests()
    {
        await _client.PollAsync();
        int before = _nas.Calls.Count;

        for (int i = 0; i < 5; i++) { _now = _now.AddSeconds(1); await _client.PollAsync(); }

        Assert.Equal(before, _nas.Calls.Count);
        Assert.Equal(1, _nas.Connections);
    }

    [Fact]
    public async Task Change_event_refreshes_only_that_collection()
    {
        await _client.PollAsync();
        _nas.Alerts = new JArray();

        await _nas.PushEvent("alert.list");
        await Task.Delay(100);
        var snap = await _client.PollAsync();

        Assert.Equal(0, snap.AlertCount);
        Assert.Equal(2, _nas.Count("alert.list"));
        Assert.Equal(1, _nas.Count("service.query"));
    }

    [Fact]
    public async Task System_info_is_refreshed_after_its_ttl()
    {
        await _client.PollAsync();
        _now = _now.AddSeconds(61);
        await _nas.PushEvent("reporting.realtime:{\"interval\":5}");   // baglanti canli
        await Task.Delay(100);
        await _client.PollAsync();

        Assert.Equal(2, _nas.Count("system.info"));
    }

    [Fact]
    public async Task Reconnects_after_drop_with_backoff()
    {
        Assert.NotNull(await _client.PollAsync());
        _nas.DropConnections();
        await Task.Delay(100);

        // Kopustan hemen sonra yeni baglanti denenebilir.
        Assert.NotNull(await _client.PollAsync());
        Assert.Equal(2, _nas.Connections);
    }

    [Fact]
    public void Backoff_grows_exponentially_and_is_capped()
    {
        var delays = Enumerable.Range(1, 9).Select(n => TruenasRpcClient.BackoffDelay(n).TotalSeconds);
        Assert.Equal(new double[] { 1, 2, 4, 8, 16, 32, 60, 60, 60 }, delays);
    }

    [Fact]
    public async Task Rejected_key_is_not_retried_until_key_changes_and_never_logged()
    {
        _client.SetApiKey("1-wrongsecret");

        for (int i = 0; i < 3; i++) { Assert.Null(await _client.PollAsync()); _now = _now.AddSeconds(30); }
        Assert.Equal(1, _nas.Count("auth.login_with_api_key"));
        Assert.Equal(0, _nas.Count("system.info"));
        Assert.DoesNotContain("wrongsecret", _log.Text);

        _client.SetApiKey(_nas.ValidKey);
        Assert.NotNull(await _client.PollAsync());
    }

    [Fact]
    public async Task Without_key_no_connection_is_made()
    {
        _client.SetApiKey(null);

        Assert.False(_client.HasKey);
        Assert.Null(await _client.PollAsync());
        Assert.Null(await _client.FetchCatalogAsync());
        Assert.Equal(0, _nas.Connections);
    }

    [Fact]
    public async Task Missing_realtime_sample_still_yields_snapshot()
    {
        _nas.PushRealtimeOnSubscribe = false;

        var snap = await _client.PollAsync();

        Assert.NotNull(snap);
        Assert.Equal(0, snap.Cpu);
        Assert.Equal("", snap.Memory);   // bilinmeyen bellek "tamamen dolu" gorunmesin
        Assert.Equal(1.5, snap.Load);
    }

    [Fact]
    public async Task Silent_realtime_stream_forces_reconnect()
    {
        await _client.PollAsync();
        _now = _now.AddSeconds(40);

        await _client.PollAsync();

        Assert.Equal(2, _nas.Connections);
    }

    [Fact]
    public async Task Catalog_is_sorted_and_pools_reduced()
    {
        var catalog = await _client.FetchCatalogAsync();

        Assert.Equal("alpha", (string)catalog.Apps[0]["name"]);
        Assert.Equal(25, (int)catalog.Pools[0]["used"]);
        Assert.Equal("tank", (string)catalog.Pools[0]["name"]);
    }

    [Theory]
    [InlineData("START", "app.start")]
    [InlineData("STOP", "app.stop")]
    public async Task App_action_calls_method_with_name(string action, string method)
    {
        await _client.AppActionAsync("alpha", action);

        Assert.Equal("alpha", (string)_nas.Last(method).Params[0]);
    }

    [Fact]
    public async Task Restart_stops_then_starts_with_blocking_jobs()
    {
        await _client.AppActionAsync("alpha", "RESTART");
        await Until(() => _nas.Count("app.start") == 1);

        Assert.False((bool)_nas.Last("core.set_options").Params[0]["legacy_jobs"]);
        var order = _nas.Calls.Select(c => c.Method).Where(m => m.StartsWith("app.")).ToList();
        Assert.Equal(new[] { "app.stop", "app.start" }, order);
    }

    [Fact]
    public async Task Restart_falls_back_to_redeploy_when_jobs_cannot_be_awaited()
    {
        _nas.MissingMethods.Add("core.set_options");

        await _client.AppActionAsync("alpha", "RESTART");
        await Until(() => _nas.Count("app.redeploy") == 1);

        Assert.Equal(0, _nas.Count("app.start"));
    }

    [Theory]
    [InlineData("REBOOT", "system.reboot")]
    [InlineData("SHUTDOWN", "system.shutdown")]
    public async Task Power_action_sends_reason(string action, string method)
    {
        await _client.PowerAsync(action);

        Assert.False(string.IsNullOrEmpty((string)_nas.Last(method).Params[0]));
    }

    [Fact]
    public async Task Service_action_uses_service_control()
    {
        await _client.ServiceActionAsync(null, "cifs", "STOP");

        var p = _nas.Last("service.control").Params;
        Assert.Equal("STOP", (string)p[0]);
        Assert.Equal("cifs", (string)p[1]);
    }

    [Fact]
    public async Task Service_action_falls_back_when_service_control_is_missing()
    {
        _nas.MissingMethods.Add("service.control");

        await _client.ServiceActionAsync(null, "cifs", "START");

        Assert.Equal("cifs", (string)_nas.Last("service.start").Params[0]);
    }

    [Fact]
    public async Task Dismiss_sends_uuid_of_active_alerts_only()
    {
        await _client.DismissAlertsAsync();

        Assert.Equal(1, _nas.Count("alert.dismiss"));
        Assert.Equal("u1", (string)_nas.Last("alert.dismiss").Params[0]);
    }

    [Fact]
    public void Factory_defaults_to_json_rpc_and_honors_rest_flag()
    {
        var config = JsonConvert.DeserializeObject<AppConfig>("{}");
        Assert.False(config.UseLegacyRestApi);

        using var rpc = TruenasClientFactory.Create(false, () => "nas", NullLog.Instance);
        using var rest = TruenasClientFactory.Create(true, () => "nas", NullLog.Instance);
        Assert.IsType<TruenasRpcClient>(rpc);
        Assert.IsType<TruenasClient>(rest);
    }

    [Fact]
    public void Default_endpoint_is_tls_current_api()
    {
        Assert.Equal("wss://192.168.1.5/api/current", new TruenasRpcOptions().Endpoint("192.168.1.5").ToString());
    }
}

sealed class CapturingLog : ILog
{
    readonly System.Text.StringBuilder _text = new();
    public string Text { get { lock (_text) return _text.ToString(); } }
    void Add(string s) { lock (_text) _text.AppendLine(s); }
    public void Debug(string msg) => Add(msg);
    public void Info(string msg) => Add(msg);
    public void Error(string msg, Exception ex = null) => Add(msg + " " + ex);
}
