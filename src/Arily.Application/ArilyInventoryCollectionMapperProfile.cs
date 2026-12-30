using Arily.Collection;
using Arily.Collection.PurchaseAdvances;
using Arily.Collection.WeighingTickets;
using Arily.Inventory;
using Arily.Inventory.InventoryLots;
using Arily.Inventory.Lots;
using Arily.Inventory.Warehouses;
using AutoMapper;

namespace Arily;

public class ArilyInventoryCollectionMapperProfile : Profile
{
    public ArilyInventoryCollectionMapperProfile()
    {
        CreateMap<WeighingTicket, WeighingTicketDto>()
            .ForMember(d => d.ScaleVerificationExpired, o => o.Ignore())
            .ForMember(d => d.NetWeightDisplay, o => o.Ignore())
            .ForMember(d => d.PayableWeightDisplay, o => o.Ignore());
        CreateMap<Arily.Scales.Scale, Arily.Scales.ScaleDto>()
            .ForMember(d => d.VerificationStatus, o => o.Ignore());
        CreateMap<ProductQualityRule, Arily.Collection.ProductQualityRules.ProductQualityRuleDto>();
        CreateMap<PurchaseAdvance, PurchaseAdvanceDto>()
            .ForMember(d => d.CashOverNonCashThreshold, o => o.Ignore());

        CreateMap<Warehouse, WarehouseDto>();
        CreateMap<Lot, LotDto>()
            .ForMember(d => d.ComplianceWarnings, o => o.Ignore())
            .ForMember(d => d.LabTestSummary, o => o.Ignore());
        CreateMap<InventoryLot, InventoryLotDto>();
    }
}
