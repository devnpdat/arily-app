using Arily.Collection;
using Arily.Collection.CollectionSessions;
using Arily.Collection.PurchaseOrders;
using Arily.Crm;
using Arily.Crm.Customers;
using Arily.Crm.FarmerGardens;
using Arily.Crm.Farmers;
using Arily.Inventory;
using Arily.Inventory.Lots;
using AutoMapper;
using Volo.Abp.AutoMapper;

namespace Arily;

public class ArilyApplicationAutoMapperProfile : Profile
{
    public ArilyApplicationAutoMapperProfile()
    {
        CreateMap<Arily.Catalog.Product, Arily.Catalog.Products.ProductDto>();

        CreateMap<Farmer, FarmerDto>();
        CreateMap<CreateUpdateFarmerDto, Farmer>()
            .IgnoreFullAuditedObjectProperties()
            .Ignore(x => x.Id)
            .Ignore(x => x.ReputationScore);

        CreateMap<Customer, CustomerDto>();
        CreateMap<CreateUpdateCustomerDto, Customer>()
            .IgnoreFullAuditedObjectProperties()
            .Ignore(x => x.Id);

        CreateMap<FarmerGarden, FarmerGardenDto>();
        CreateMap<CreateUpdateFarmerGardenDto, FarmerGarden>()
            .IgnoreFullAuditedObjectProperties()
            .Ignore(x => x.Id)
            .Ignore(x => x.FarmerId)
            .Ignore(x => x.BoundaryGeoJson)
            .Ignore(x => x.BoundaryAreaHectare)
            .Ignore(x => x.GrowingAreaCode)
            .Ignore(x => x.DeforestationFreeDeclaredAt)
            .Ignore(x => x.DeforestationFreeDeclarationSource)
            .Ignore(x => x.DeforestationFreeEvidenceRef);

        CreateMap<GardenCertification, GardenCertificationDto>();
        CreateMap<LotLabTest, LotLabTestDto>();

        CreateMap<CollectionSession, CollectionSessionDto>()
            .ForMember(d => d.TotalQuantityKg, o => o.Ignore())
            .ForMember(d => d.TotalAmount, o => o.Ignore())
            .ForMember(d => d.OrderCount, o => o.Ignore());
        CreateMap<PurchaseOrder, PurchaseOrderDto>();
        CreateMap<PriceCommitment, Arily.Collection.PriceCommitments.PriceCommitmentDto>()
            .ForMember(d => d.EffectiveStatus, o => o.Ignore());
        CreateMap<HarvestForecast, Arily.Collection.HarvestForecasts.HarvestForecastDto>();

        CreateMap<Arily.PriceBoard.PriceBoardEntry, Arily.PriceBoard.PriceBoardEntryDto>();
        CreateMap<Arily.PriceBoard.PriceBoardEntry, Arily.PriceBoard.TodayPriceDto>();
    }
}
