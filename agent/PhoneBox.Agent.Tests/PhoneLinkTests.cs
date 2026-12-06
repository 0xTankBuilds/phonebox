using PhoneBox.Agent;
using Xunit;

/// <summary>
/// The tray and the macOS menu bar said "waiting for phone" while the panel ran over Wi-Fi (#1161): they went by USB
/// alone. They now go by the same link as the settings badge.
/// </summary>
[Collection("Approval request expiry")] // shares the static PhoneLastSeen with ApprovalExpiryTests
public sealed class PhoneLinkTests : IDisposable
{
    private readonly long _phone = Interlocked.Read(ref ApprovalStore.PhoneLastSeen);

    public void Dispose() => Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, _phone);

    private static void SeenAgo(long ms) =>
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ms);

    [Fact]
    public void A_phone_streaming_over_wifi_counts_as_connected()
    {
        SeenAgo(500);
        Assert.Equal("Wi-Fi", ApprovalStore.LinkVia(usb: false));
        Assert.Equal("Phone connected (Wi-Fi)", MacMenuBar.PhoneTitle(ApprovalStore.LinkVia(usb: false)));
    }

    [Fact]
    public void Usb_wins_over_wifi()
    {
        SeenAgo(500);
        Assert.Equal("USB", ApprovalStore.LinkVia(usb: true));
        Assert.Equal("Phone connected", MacMenuBar.PhoneTitle("USB"));
    }

    [Fact]
    public void A_phone_gone_quiet_is_waited_for()
    {
        SeenAgo(60_000);
        Assert.Null(ApprovalStore.LinkVia(usb: false));
        Assert.Equal("Waiting for a phone…", MacMenuBar.PhoneTitle(null));
        Interlocked.Exchange(ref ApprovalStore.PhoneLastSeen, 0);
        Assert.Null(ApprovalStore.LinkVia(usb: false));
    }
}
