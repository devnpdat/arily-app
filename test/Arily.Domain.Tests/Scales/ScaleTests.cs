using System;
using Arily.Enums;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Scales;

public class ScaleTests
{
    private static readonly DateOnly Today = new(2026, 12, 29);

    private static Scale Create(
        string code = "C-01",
        decimal maxCapacityKg = 500,
        decimal? divisionKg = 0.1m,
        DateOnly? verifiedAt = null,
        DateOnly? expiresAt = null) =>
        new(Guid.NewGuid(), null, code, "Can 1", "SN-1", maxCapacityKg, divisionKg, "KD-001", verifiedAt, expiresAt);

    [Fact]
    public void Create_Valid_Should_Be_Active_And_Trim_Code()
    {
        var scale = Create(code: "  C-01  ");

        scale.Code.ShouldBe("C-01");
        scale.IsActive.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_Code_Should_Throw(string code)
    {
        Should.Throw<BusinessException>(() => Create(code: code))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleCodeInvalid);
    }

    [Fact]
    public void Code_Longer_Than_32_Should_Throw()
    {
        Should.Throw<BusinessException>(() => Create(code: new string('A', 33)))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleCodeInvalid);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Capacity_Must_Be_Positive(int capacity)
    {
        Should.Throw<BusinessException>(() => Create(maxCapacityKg: capacity))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleCapacityMustBePositive);
    }

    [Fact]
    public void Division_Zero_Should_Throw_But_Null_Is_Allowed()
    {
        Should.Throw<BusinessException>(() => Create(divisionKg: 0))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleDivisionMustBePositive);
        Create(divisionKg: null).DivisionKg.ShouldBeNull();
    }

    [Fact]
    public void ExpiresAt_Before_VerifiedAt_Should_Throw()
    {
        Should.Throw<BusinessException>(() => Create(verifiedAt: Today, expiresAt: Today.AddDays(-1)))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleVerificationDatesInvalid);
    }

    [Fact]
    public void ExpiresAt_Equal_VerifiedAt_Is_Allowed()
    {
        Create(verifiedAt: Today, expiresAt: Today).VerificationExpiresAt.ShouldBe(Today);
    }

    [Fact]
    public void Failed_Update_Should_Not_Change_State()
    {
        var scale = Create(expiresAt: Today.AddDays(100));

        Should.Throw<BusinessException>(() =>
            scale.Update("Ten moi", null, -5, null, null, null, null));

        scale.Name.ShouldBe("Can 1");
        scale.MaxCapacityKg.ShouldBe(500);
        scale.VerificationExpiresAt.ShouldBe(Today.AddDays(100));
    }

    [Fact]
    public void Status_Unknown_When_No_ExpiryDate()
    {
        Create(expiresAt: null).GetVerificationStatus(Today).ShouldBe(ScaleVerificationStatus.Unknown);
    }

    [Theory]
    [InlineData(-1, ScaleVerificationStatus.Expired)]
    [InlineData(0, ScaleVerificationStatus.ExpiringSoon)]
    [InlineData(30, ScaleVerificationStatus.ExpiringSoon)]
    [InlineData(31, ScaleVerificationStatus.Valid)]
    [InlineData(365, ScaleVerificationStatus.Valid)]
    public void Status_By_Days_Left(int daysLeft, ScaleVerificationStatus expected)
    {
        Create(expiresAt: Today.AddDays(daysLeft)).GetVerificationStatus(Today).ShouldBe(expected);
    }

    [Fact]
    public void ToVietnamDate_Rolls_Over_At_1700_Utc()
    {
        // 16:59 UTC = 23:59 VN cùng ngày; 17:00 UTC = 00:00 VN ngày hôm sau.
        Scale.ToVietnamDate(new DateTime(2026, 12, 29, 16, 59, 0, DateTimeKind.Utc)).ShouldBe(new DateOnly(2026, 12, 29));
        Scale.ToVietnamDate(new DateTime(2026, 12, 29, 17, 0, 0, DateTimeKind.Utc)).ShouldBe(new DateOnly(2026, 12, 30));
    }

    [Fact]
    public void EnsureCanWeigh_Over_Capacity_Or_Inactive_Should_Throw()
    {
        var scale = Create(maxCapacityKg: 100);

        scale.EnsureCanWeigh(100);
        Should.Throw<BusinessException>(() => scale.EnsureCanWeigh(100.001m))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleOverCapacity);

        scale.Deactivate();
        Should.Throw<BusinessException>(() => scale.EnsureCanWeigh(10))
            .Code.ShouldBe(ArilyDomainErrorCodes.ScaleInactive);
    }
}
