using System;
using System.Threading.Tasks;
using Arily.Catalog;
using Arily.Catalog.Products;
using Shouldly;
using Volo.Abp;
using Volo.Abp.MultiTenancy;
using Xunit;

namespace Arily.EntityFrameworkCore.Applications;

/// <summary>P3-03b: mã HS của sản phẩm (validate, tạo/sửa qua AppService).</summary>
public class ProductHsCodeTests : ArilyEntityFrameworkCoreTestBase
{
    private readonly IProductAppService _products;
    private readonly ICurrentTenant _currentTenant;

    public ProductHsCodeTests()
    {
        _products = GetRequiredService<IProductAppService>();
        _currentTenant = GetRequiredService<ICurrentTenant>();
    }

    [Theory]
    [InlineData("0901", "0901")]
    [InlineData("0901.11", "0901.11")]
    [InlineData("090111", "090111")]
    [InlineData("4001.22", "4001.22")]
    [InlineData("  0901 . 11 ", "0901.11")]
    [InlineData("0901.11.00", "0901.11.00")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("   ", null)]
    public void NormalizeHsCode_Accepts_Valid_Values(string? input, string? expected)
    {
        Product.NormalizeHsCode(input).ShouldBe(expected);
    }

    [Theory]
    [InlineData("090")]
    [InlineData("0.9.0")]
    [InlineData("abcd")]
    [InlineData("0901A")]
    [InlineData("0901-11")]
    [InlineData(".0901")]
    [InlineData("0901.")]
    [InlineData("0901..11")]
    [InlineData("09011100000")]
    [InlineData("0901.11.000")]
    public void NormalizeHsCode_Rejects_Invalid_Values(string input)
    {
        var ex = Should.Throw<BusinessException>(() => Product.NormalizeHsCode(input));
        ex.Code.ShouldBe(ArilyDomainErrorCodes.ProductInvalidHsCode);
    }

    [Fact]
    public void SetHsCode_Invalid_Keeps_Old_Value()
    {
        var product = new Product(Guid.NewGuid(), null, Guid.NewGuid(), Guid.NewGuid(), "SP-X", "Ca phe");
        product.SetHsCode("0901");
        Should.Throw<BusinessException>(() => product.SetHsCode("xx"));
        product.HsCode.ShouldBe("0901");
        product.SetHsCode("");
        product.HsCode.ShouldBeNull();
    }

    private static CreateUpdateProductDto NewInput(string code, string? hsCode) => new()
    {
        ProductCategoryId = Guid.NewGuid(),
        UnitOfMeasureId = Guid.NewGuid(),
        Code = code,
        Name = "Ca phe nhan",
        HsCode = hsCode
    };

    [Fact]
    public async Task Create_And_Update_Product_With_HsCode()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var created = await WithUnitOfWorkAsync(() => _products.CreateAsync(NewInput("HS-1", " 0901.11 ")));
            created.HsCode.ShouldBe("0901.11");

            var updated = await WithUnitOfWorkAsync(() => _products.UpdateAsync(created.Id, NewInput("HS-1", "4001.22")));
            updated.HsCode.ShouldBe("4001.22");

            var read = await WithUnitOfWorkAsync(() => _products.GetAsync(created.Id));
            read.HsCode.ShouldBe("4001.22");

            var cleared = await WithUnitOfWorkAsync(() => _products.UpdateAsync(created.Id, NewInput("HS-1", null)));
            cleared.HsCode.ShouldBeNull();
        }
    }

    [Fact]
    public async Task Create_With_Invalid_HsCode_Throws_And_Update_Does_Not_Change_Existing()
    {
        using (_currentTenant.Change(Guid.NewGuid()))
        {
            var ex = await Should.ThrowAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(() => _products.CreateAsync(NewInput("HS-2", "12"))));
            ex.Code.ShouldBe(ArilyDomainErrorCodes.ProductInvalidHsCode);

            var created = await WithUnitOfWorkAsync(() => _products.CreateAsync(NewInput("HS-3", "0901")));
            await Should.ThrowAsync<BusinessException>(() =>
                WithUnitOfWorkAsync(() => _products.UpdateAsync(created.Id, NewInput("HS-3", "abc"))));
            (await WithUnitOfWorkAsync(() => _products.GetAsync(created.Id))).HsCode.ShouldBe("0901");
        }
    }
}
