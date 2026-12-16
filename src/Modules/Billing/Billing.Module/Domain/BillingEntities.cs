using HospitalErp.Modules.Billing.Contracts;
using HospitalErp.SharedKernel.Domain;

namespace HospitalErp.Modules.Billing.Module.Domain;

public sealed class ChargeMasterItem : Entity, IOrganizationScoped
{
    public Guid OrganizationId { get; set; }
    public Guid? BranchId { get; set; } // NULL = Organization default; non-null = branch override
    public string ItemCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string ServiceCategory { get; set; } = "CONSULTATION"; // CONSULTATION, LAB, PHARMACY, PROCEDURE, BED_CHARGE, RADIOLOGY, CONSUMABLE
    public string? CptCode { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxRatePct { get; set; }
    public string? GlRevenueAccountCode { get; set; }
    public bool IsActive { get; set; } = true;
}

public sealed class ErpInvoice : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public Guid PatientId { get; set; }
    public Guid? EncounterId { get; set; }
    public Guid? AppointmentId { get; set; }
    public string PayerType { get; set; } = "SELF"; // SELF, INSURANCE, CORPORATE
    public string? InsurancePolicyRef { get; set; }
    public string Currency { get; set; } = "USD";
    public decimal Subtotal { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal TotalAmount { get; set; }
    public decimal InsurancePayable { get; set; }
    public decimal PatientPayable { get; set; }
    public decimal PaidAmount { get; set; }
    public decimal BalanceDue { get; set; }
    public string Status { get; set; } = "OPEN"; // DRAFT, OPEN, PARTIALLY_PAID, PAID, VOID, REFUNDED
    public DateOnly DueDate { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(7));
    public DateTime IssuedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? PaidAtUtc { get; set; }

    public ICollection<InvoiceLine> Lines { get; set; } = new List<InvoiceLine>();
    public ICollection<PaymentTransaction> Payments { get; set; } = new List<PaymentTransaction>();

    public void RecalculateTotals()
    {
        Subtotal = Lines.Sum(l => decimal.Round(l.Quantity * l.UnitPrice, 2, MidpointRounding.AwayFromZero));
        var lineDiscounts = Lines.Sum(l => l.DiscountAmount);
        TaxAmount = Lines.Sum(l => l.TaxAmount);
        TotalAmount = Math.Max(0m, Subtotal - lineDiscounts - DiscountAmount + TaxAmount);
        PatientPayable = Math.Max(0m, TotalAmount - InsurancePayable);

        var netPaid = Payments
            .Where(p => p.Status == "SUCCEEDED")
            .Sum(p => p.TransactionType == "REFUND" ? -p.Amount : p.Amount);

        PaidAmount = Math.Max(0m, netPaid);
        BalanceDue = Math.Max(0m, PatientPayable - PaidAmount);

        if (Status == "VOID") return;

        var wasPaid = Status == "PAID";
        if (TotalAmount > 0 && BalanceDue == 0)
        {
            Status = "PAID";
            PaidAtUtc ??= DateTime.UtcNow;
            if (!wasPaid)
            {
                RaiseDomainEvent(new InvoicePaidDomainEvent(Id, BranchId, PatientId, AppointmentId, EncounterId, PaidAmount));
            }
        }
        else if (PaidAmount > 0 && BalanceDue > 0)
        {
            Status = "PARTIALLY_PAID";
        }
        else if (netPaid <= 0 && Payments.Any(p => p.TransactionType == "REFUND" && p.Status == "SUCCEEDED"))
        {
            Status = "REFUNDED";
        }
        else
        {
            Status = "OPEN";
        }
    }
}

public sealed class InvoiceLine : Entity
{
    public Guid InvoiceId { get; set; }
    public string SourceModule { get; set; } = "MANUAL";
    public Guid? SourceReferenceId { get; set; }
    public Guid? ChargeMasterId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; } = 1m;
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal LineTotal { get; set; }
    public Guid? DepartmentId { get; set; }

    public ErpInvoice Invoice { get; set; } = null!;
}

public sealed class PaymentTransaction : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public string ReceiptNumber { get; set; } = string.Empty;
    public Guid InvoiceId { get; set; }
    public Guid? CashierShiftId { get; set; }
    public string PaymentMethod { get; set; } = "CASH"; // CASH, CARD_POS, STRIPE_ONLINE, BANK_TRANSFER, MOBILE_WALLET
    public string TransactionType { get; set; } = "PAYMENT"; // PAYMENT, REFUND, ADVANCE_DEPOSIT
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "USD";
    public string Status { get; set; } = "SUCCEEDED"; // PENDING, SUCCEEDED, FAILED, REVERSED
    public string? ExternalGatewayId { get; set; }
    public string IdempotencyKey { get; set; } = string.Empty;
    public Guid? ProcessedByUserId { get; set; }
    public DateTime ProcessedAtUtc { get; set; } = DateTime.UtcNow;

    public ErpInvoice Invoice { get; set; } = null!;
    public CashierShift? CashierShift { get; set; }
}

public sealed class CashierShift : Entity, IBranchScoped
{
    public Guid OrganizationId { get; set; }
    public Guid BranchId { get; set; }
    public Guid CashierUserId { get; set; }
    public DateTime OpenedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ClosedAtUtc { get; set; }
    public decimal OpeningFloat { get; set; }
    public decimal ExpectedCash { get; set; }
    public decimal? CountedCash { get; set; }
    public decimal? Variance { get; set; }
    public string Status { get; set; } = "OPEN"; // OPEN, CLOSED, VERIFIED
}

public sealed class BillingSequenceCounter
{
    public Guid OrganizationId { get; set; }
    public string Prefix { get; set; } = "INV";
    public int Year { get; set; }
    public long LastValue { get; set; }
}
