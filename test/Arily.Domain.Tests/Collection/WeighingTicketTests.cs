using System;
using Shouldly;
using Volo.Abp;
using Xunit;

namespace Arily.Collection;

public class WeighingTicketTests
{
    private static WeighingTicket Create(decimal gross, decimal tare) =>
        new(Guid.NewGuid(), null, Guid.NewGuid(), "WT-001", gross, tare, DateTime.UtcNow);

    [Fact]
    public void Gross_Zero_Should_Throw()
    {
        var ex = Should.Throw<BusinessException>(() => Create(0, 0));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeighingGrossMustBePositive);
    }

    [Fact]
    public void Negative_Tare_Should_Throw()
    {
        var ex = Should.Throw<BusinessException>(() => Create(100, -1));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeighingTareMustNotBeNegative);
    }

    [Fact]
    public void Tare_Not_Less_Than_Gross_Should_Throw()
    {
        var ex = Should.Throw<BusinessException>(() => Create(100, 100));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.WeighingTareMustBeLessThanGross);
    }

    [Fact]
    public void Valid_Input_Should_Compute_Net()
    {
        Create(100, 5).NetWeightKg.ShouldBe(95);
    }
}
