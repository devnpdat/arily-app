using System;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Collection;

public class PriceCommitmentTests
{
    private static readonly DateTime Now = new(2026, 12, 29, 3, 0, 0, DateTimeKind.Utc);
    private static readonly DateOnly Today = new(2026, 12, 29);

    private static PriceCommitment NewDraft(
        decimal price = 12_000, DateOnly? from = null, DateOnly? to = null, string? note = null)
        => new(Guid.NewGuid(), Guid.NewGuid(), "GH-2026-000001", Guid.NewGuid(), Guid.NewGuid(), null,
            price, 100, from ?? Today, to ?? Today.AddDays(10), note);

    private static PriceCommitment NewSent()
    {
        var c = NewDraft();
        c.Send(Now, Today);
        return c;
    }

    private static PriceCommitment NewConfirmed()
    {
        var c = NewSent();
        c.Confirm(Now, Today, "hash");
        return c;
    }

    [Fact]
    public void Full_Lifecycle_Draft_Sent_Confirmed()
    {
        var c = NewDraft();
        c.Status.ShouldBe(PriceCommitmentStatus.Draft);

        c.Send(Now, Today);
        c.Status.ShouldBe(PriceCommitmentStatus.Sent);
        c.TraderConfirmedAt.ShouldBe(Now);

        c.Confirm(Now.AddHours(1), Today, "abc").ShouldBeTrue();
        c.Status.ShouldBe(PriceCommitmentStatus.Confirmed);
        c.ConfirmedAt.ShouldBe(Now.AddHours(1));
        c.ConfirmedIpHash.ShouldBe("abc");
    }

    [Fact]
    public void Sent_Can_Be_Rejected_With_Reason()
    {
        var c = NewSent();
        c.Reject(Now, Today, "  Gia thap  ").ShouldBeTrue();
        c.Status.ShouldBe(PriceCommitmentStatus.Rejected);
        c.RejectReason.ShouldBe("Gia thap");
        c.RejectedAt.ShouldBe(Now);
    }

    [Fact]
    public void Draft_Cannot_Be_Confirmed_Or_Rejected_By_Farmer()
    {
        Should.Throw<BusinessException>(() => NewDraft().Confirm(Now, Today, null))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);
        Should.Throw<BusinessException>(() => NewDraft().Reject(Now, Today, null))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);
    }

    [Fact]
    public void Confirm_Twice_Is_Idempotent_And_Keeps_First_Time()
    {
        var c = NewSent();
        c.Confirm(Now, Today, "h1").ShouldBeTrue();
        c.Confirm(Now.AddHours(5), Today, "h2").ShouldBeFalse();
        c.ConfirmedAt.ShouldBe(Now);
        c.ConfirmedIpHash.ShouldBe("h1");
    }

    [Fact]
    public void Reject_After_Confirmed_Is_Not_Allowed()
    {
        Should.Throw<BusinessException>(() => NewConfirmed().Reject(Now, Today, null))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentInvalidTransition);
    }

    [Fact]
    public void Cannot_Edit_After_Sent_Or_Confirmed()
    {
        foreach (var c in new[] { NewSent(), NewConfirmed() })
        {
            Should.Throw<BusinessException>(() => c.Update(null, 20_000, null, Today, Today.AddDays(1), null))
                .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentNotDraft);
            c.PricePerKg.ShouldBe(12_000);
        }
    }

    [Fact]
    public void Draft_Can_Be_Edited()
    {
        var c = NewDraft();
        c.Update(null, 13_000, 50, Today, Today.AddDays(3), "ghi chu");
        c.PricePerKg.ShouldBe(13_000);
        c.HarvestTo.ShouldBe(Today.AddDays(3));
        c.Note.ShouldBe("ghi chu");
    }

    [Fact]
    public void Cancel_Draft_Or_Sent_Without_Reason_Is_Ok()
    {
        var d = NewDraft();
        d.Cancel(null, Now);
        d.Status.ShouldBe(PriceCommitmentStatus.Cancelled);

        var s = NewSent();
        s.Cancel(null, Now);
        s.Status.ShouldBe(PriceCommitmentStatus.Cancelled);
    }

    [Fact]
    public void Cancel_Confirmed_Requires_Reason()
    {
        var c = NewConfirmed();
        Should.Throw<BusinessException>(() => c.Cancel("  ", Now))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentCancelReasonRequired);
        c.Status.ShouldBe(PriceCommitmentStatus.Confirmed);

        c.Cancel("Nong dan doi y", Now);
        c.Status.ShouldBe(PriceCommitmentStatus.Cancelled);
        c.CancelReason.ShouldBe("Nong dan doi y");
    }

    [Fact]
    public void Cancelled_Or_Rejected_Cannot_Be_Cancelled_Again()
    {
        var c = NewDraft();
        c.Cancel(null, Now);
        Should.Throw<BusinessException>(() => c.Cancel(null, Now));

        var r = NewSent();
        r.Reject(Now, Today, null);
        Should.Throw<BusinessException>(() => r.Cancel(null, Now));
    }

    [Fact]
    public void Past_Harvest_To_And_Not_Confirmed_Is_Expired()
    {
        var past = NewDraft(from: Today.AddDays(-10), to: Today.AddDays(-1));
        past.GetEffectiveStatus(Today).ShouldBe(PriceCommitmentStatus.Expired);
        past.Status.ShouldBe(PriceCommitmentStatus.Draft);

        var sent = NewSent();
        sent.GetEffectiveStatus(Today.AddDays(11)).ShouldBe(PriceCommitmentStatus.Expired);
        sent.GetEffectiveStatus(Today.AddDays(10)).ShouldBe(PriceCommitmentStatus.Sent);

        // Đã Confirmed thì không bao giờ thành Expired.
        NewConfirmed().GetEffectiveStatus(Today.AddDays(100)).ShouldBe(PriceCommitmentStatus.Confirmed);
    }

    [Fact]
    public void Expired_Cannot_Be_Sent_Or_Confirmed()
    {
        var past = NewDraft(from: Today.AddDays(-10), to: Today.AddDays(-1));
        Should.Throw<BusinessException>(() => past.Send(Now, Today))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentExpired);

        var sent = NewSent();
        Should.Throw<BusinessException>(() => sent.Confirm(Now, Today.AddDays(11), null))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentExpired);
    }

    [Fact]
    public void Invalid_Price_Or_Dates_Are_Rejected()
    {
        Should.Throw<BusinessException>(() => NewDraft(price: 0))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentPriceInvalid);
        Should.Throw<BusinessException>(() => NewDraft(price: -5))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentPriceInvalid);
        Should.Throw<BusinessException>(() => NewDraft(from: Today.AddDays(2), to: Today))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentDatesInvalid);
        Should.Throw<BusinessException>(() => NewDraft(note: new string('a', 501)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentFieldInvalid);
    }

    [Fact]
    public void Reject_Reason_Over_200_Chars_Is_Rejected()
    {
        Should.Throw<BusinessException>(() => NewSent().Reject(Now, Today, new string('a', 201)))
            .Code.ShouldBe(ArilyDomainErrorCodes.PriceCommitmentFieldInvalid);
    }

    [Fact]
    public void Below_Committed_Price_Rules()
    {
        var c = NewConfirmed(); // 12.000 đ/kg, từ hôm nay đến +10 ngày
        c.IsBelowCommittedPrice(Today, 11_999).ShouldBeTrue();
        c.IsBelowCommittedPrice(Today, 12_000).ShouldBeFalse();   // bằng giá: không cờ
        c.IsBelowCommittedPrice(Today, 15_000).ShouldBeFalse();
        c.IsBelowCommittedPrice(Today.AddDays(-1), 1_000).ShouldBeFalse(); // trước khoảng
        c.IsBelowCommittedPrice(Today.AddDays(11), 1_000).ShouldBeFalse(); // sau khoảng
        c.IsBelowCommittedPrice(Today.AddDays(10), 1_000).ShouldBeTrue();  // biên cuối

        // Chưa Confirmed thì không cờ.
        NewSent().IsBelowCommittedPrice(Today, 1_000).ShouldBeFalse();
    }
}
