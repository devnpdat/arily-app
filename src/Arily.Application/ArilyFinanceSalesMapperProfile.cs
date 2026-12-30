using Arily.Disputes;
using Arily.EInvoicing;
using Arily.Finance;
using Arily.Finance.BusinessLedger;
using Arily.Finance.FarmerDebtLedgers;
using Arily.Finance.FarmerPayments;
using Arily.Finance.LossAdjustmentOrders;
using Arily.Sales;
using Arily.Sales.CustomerDebtLedgers;
using Arily.Sales.SalesOrders;
using AutoMapper;

namespace Arily;

public class ArilyFinanceSalesMapperProfile : Profile
{
    public ArilyFinanceSalesMapperProfile()
    {
        CreateMap<LossAdjustmentOrder, LossAdjustmentOrderDto>();
        CreateMap<FarmerDebtLedger, FarmerDebtLedgerDto>();
        CreateMap<FarmerPayment, FarmerPaymentDto>()
            .ForMember(d => d.CashOverNonCashThreshold, o => o.Ignore());
        CreateMap<BusinessExpense, BusinessExpenseDto>();

        CreateMap<Dispute, DisputeDto>().ForMember(d => d.Events, o => o.Ignore());
        CreateMap<DisputeEvent, DisputeEventDto>();
        CreateMap<DeductionReason, DeductionReasonDto>();
        CreateMap<WeighingDeductionLine, WeighingDeductionLineDto>();

        CreateMap<SalesOrderDetail, SalesOrderDetailDto>();
        CreateMap<SalesOrder, SalesOrderDto>();
        CreateMap<CustomerDebtLedger, CustomerDebtLedgerDto>();
        CreateMap<EInvoice, EInvoiceDto>();
    }
}
