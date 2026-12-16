using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace HospitalErp.Infrastructure.Documents;

public interface IErpPdfGenerator
{
    byte[] RenderInvoicePdf(InvoicePdfModel model);
    byte[] RenderPrescriptionPdf(PrescriptionPdfModel model);
    byte[] RenderLabReportPdf(LabReportPdfModel model);
    byte[] RenderDischargeSummaryPdf(DischargeSummaryPdfModel model);
    byte[] RenderRadiologyReportPdf(RadiologyReportPdfModel model);
}

public sealed record InvoicePdfLine(string Description, decimal Quantity, decimal UnitPrice, decimal Discount, decimal Tax, decimal LineTotal);
public sealed record InvoicePdfModel(
    string HospitalName,
    string BranchName,
    string InvoiceNumber,
    DateTime IssuedAtUtc,
    string Status,
    string PatientName,
    string PatientMrn,
    string Currency,
    IReadOnlyList<InvoicePdfLine> Lines,
    decimal Subtotal,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal TotalAmount,
    decimal PaidAmount,
    decimal BalanceDue);

public sealed record PrescriptionPdfItem(string Medication, string Dosage, string Route, string Frequency, int DurationDays, decimal Quantity, string? Instructions);
public sealed record PrescriptionPdfModel(
    string HospitalName,
    string BranchName,
    string PrescriptionNumber,
    DateTime IssuedAtUtc,
    string PatientName,
    string PatientMrn,
    string DoctorName,
    IReadOnlyList<PrescriptionPdfItem> Items,
    string? ClinicalNotes);

public sealed record LabReportPdfResultRow(string TestName, string Value, string Unit, string ReferenceRange, string Flag);
public sealed record LabReportPdfModel(
    string HospitalName,
    string BranchName,
    string OrderNumber,
    DateTime OrderedAtUtc,
    DateTime? VerifiedAtUtc,
    string PatientName,
    string PatientMrn,
    string Priority,
    IReadOnlyList<LabReportPdfResultRow> Results);

public sealed record DischargeSummaryPdfModel(
    string HospitalName,
    string BranchName,
    string AdmissionNumber,
    string PatientName,
    string PatientMrn,
    string AttendingDoctor,
    string WardAndBed,
    DateTime AdmittedAtUtc,
    DateTime DischargedAtUtc,
    string DischargeDisposition,
    string FinalDiagnosis,
    string HospitalCourseSummary,
    string? DischargeMedications,
    string? FollowUpInstructions);

public sealed record RadiologyReportPdfModel(
    string HospitalName,
    string BranchName,
    string OrderNumber,
    string AccessionNumber,
    string? StudyInstanceUid,
    string Modality,
    string ProcedureName,
    string PatientName,
    string PatientMrn,
    DateTime OrderedAtUtc,
    DateTime? FinalizedAtUtc,
    string? ClinicalIndication,
    string Findings,
    string Impression,
    bool IsCriticalFinding,
    string RadiologistLabel);

public sealed class QuestPdfGenerator : IErpPdfGenerator
{
    static QuestPdfGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] RenderInvoicePdf(InvoicePdfModel model)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.HospitalName).Bold().FontSize(16).FontColor(Colors.Teal.Darken2);
                    col.Item().Text($"{model.BranchName}  |  Tax Invoice / Receipt").FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Patient: {model.PatientName}").Bold();
                            c.Item().Text($"MRN: {model.PatientMrn}");
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().Text($"Invoice #: {model.InvoiceNumber}").Bold();
                            c.Item().Text($"Date: {model.IssuedAtUtc:yyyy-MM-dd HH:mm} UTC");
                            c.Item().Text($"Status: {model.Status}").Bold();
                        });
                    });

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(4);
                            columns.RelativeColumn(1);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1.5f);
                        });

                        table.Header(h =>
                        {
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Description").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).AlignRight().Text("Qty").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).AlignRight().Text("Unit").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).AlignRight().Text("Tax").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).AlignRight().Text("Total").Bold();
                        });

                        foreach (var line in model.Lines)
                        {
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(line.Description);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).AlignRight().Text($"{line.Quantity:0.##}");
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).AlignRight().Text($"{line.UnitPrice:0.00}");
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).AlignRight().Text($"{line.Tax:0.00}");
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).AlignRight().Text($"{line.LineTotal:0.00}");
                        }
                    });

                    col.Item().AlignRight().Column(tot =>
                    {
                        tot.Spacing(2);
                        tot.Item().Text($"Subtotal: {model.Currency} {model.Subtotal:0.00}");
                        tot.Item().Text($"Discount: -{model.Currency} {model.DiscountAmount:0.00}");
                        tot.Item().Text($"Tax: {model.Currency} {model.TaxAmount:0.00}");
                        tot.Item().Text($"Total: {model.Currency} {model.TotalAmount:0.00}").Bold().FontSize(12);
                        tot.Item().Text($"Paid: {model.Currency} {model.PaidAmount:0.00}");
                        tot.Item().Text($"Balance Due: {model.Currency} {model.BalanceDue:0.00}").Bold().FontColor(Colors.Red.Darken1);
                    });
                });

                page.Footer().AlignCenter().Text("Generated by PatientCare Hospital ERP").FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }

    public byte[] RenderPrescriptionPdf(PrescriptionPdfModel model)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.HospitalName).Bold().FontSize(16).FontColor(Colors.Teal.Darken2);
                    col.Item().Text($"{model.BranchName}  |  Electronic Prescription (Rx)").FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Patient: {model.PatientName}").Bold();
                            c.Item().Text($"MRN: {model.PatientMrn}");
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().Text($"Rx #: {model.PrescriptionNumber}").Bold();
                            c.Item().Text($"Issued: {model.IssuedAtUtc:yyyy-MM-dd} UTC");
                            c.Item().Text($"Prescriber: {model.DoctorName}");
                        });
                    });

                    col.Item().Text("Rx").Bold().FontSize(18).FontColor(Colors.Teal.Darken2);

                    foreach (var item in model.Items)
                    {
                        col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text($"{item.Medication}  ({item.Dosage} - {item.Route})").Bold();
                            c.Item().Text($"Frequency: {item.Frequency}  |  Duration: {item.DurationDays} days  |  Qty: {item.Quantity:0.##}");
                            if (!string.IsNullOrWhiteSpace(item.Instructions))
                                c.Item().Text($"Instructions: {item.Instructions}").Italic();
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(model.ClinicalNotes))
                    {
                        col.Item().PaddingTop(6).Text($"Clinical Notes: {model.ClinicalNotes}");
                    }
                });

                page.Footer().AlignCenter().Text("Digitally Signed Electronic Prescription — PatientCare Hospital ERP").FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }

    public byte[] RenderLabReportPdf(LabReportPdfModel model)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.HospitalName).Bold().FontSize(16).FontColor(Colors.Teal.Darken2);
                    col.Item().Text($"{model.BranchName}  |  Laboratory Investigation Report").FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Patient: {model.PatientName}").Bold();
                            c.Item().Text($"MRN: {model.PatientMrn}");
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().Text($"Order #: {model.OrderNumber}").Bold();
                            c.Item().Text($"Priority: {model.Priority}");
                            c.Item().Text($"Verified: {(model.VerifiedAtUtc.HasValue ? model.VerifiedAtUtc.Value.ToString("yyyy-MM-dd HH:mm") + " UTC" : "Pending")}");
                        });
                    });

                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.RelativeColumn(3);
                            columns.RelativeColumn(1.5f);
                            columns.RelativeColumn(1.2f);
                            columns.RelativeColumn(2);
                            columns.RelativeColumn(1.3f);
                        });

                        table.Header(h =>
                        {
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Test").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Result").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Unit").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Ref. Range").Bold();
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(5).Text("Flag").Bold();
                        });

                        foreach (var r in model.Results)
                        {
                            var isCritical = r.Flag.StartsWith("CRITICAL", StringComparison.OrdinalIgnoreCase);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(r.TestName);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(r.Value).Bold();
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(r.Unit);
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(r.ReferenceRange);
                            var flagCell = table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(5).Text(r.Flag).Bold();
                            if (isCritical) flagCell.FontColor(Colors.Red.Darken2);
                        }
                    });
                });

                page.Footer().AlignCenter().Text("Verified Clinical Laboratory Report — PatientCare Hospital ERP").FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }

    public byte[] RenderDischargeSummaryPdf(DischargeSummaryPdfModel model)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.HospitalName).Bold().FontSize(16).FontColor(Colors.Teal.Darken2);
                    col.Item().Text($"{model.BranchName}  |  Inpatient Discharge Summary").FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Patient: {model.PatientName}").Bold();
                            c.Item().Text($"MRN: {model.PatientMrn}");
                            c.Item().Text($"Ward / Bed: {model.WardAndBed}");
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().Text($"Admission #: {model.AdmissionNumber}").Bold();
                            c.Item().Text($"Admitted: {model.AdmittedAtUtc:yyyy-MM-dd HH:mm} UTC");
                            c.Item().Text($"Discharged: {model.DischargedAtUtc:yyyy-MM-dd HH:mm} UTC");
                            c.Item().Text($"Disposition: {model.DischargeDisposition}").Bold();
                        });
                    });

                    col.Item().Text($"Attending Physician: {model.AttendingDoctor}").SemiBold();
                    col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                    {
                        c.Item().Text("Final Diagnosis").Bold().FontColor(Colors.Teal.Darken2);
                        c.Item().Text(model.FinalDiagnosis);
                    });

                    col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                    {
                        c.Item().Text("Hospital Course & Clinical Summary").Bold().FontColor(Colors.Teal.Darken2);
                        c.Item().Text(model.HospitalCourseSummary);
                    });

                    if (!string.IsNullOrWhiteSpace(model.DischargeMedications))
                    {
                        col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text("Discharge Medications").Bold().FontColor(Colors.Teal.Darken2);
                            c.Item().Text(model.DischargeMedications);
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(model.FollowUpInstructions))
                    {
                        col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text("Follow-Up & Warning Signs").Bold().FontColor(Colors.Teal.Darken2);
                            c.Item().Text(model.FollowUpInstructions);
                        });
                    }
                });

                page.Footer().AlignCenter().Text("Official Inpatient Discharge Summary — PatientCare Hospital ERP").FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }

    public byte[] RenderRadiologyReportPdf(RadiologyReportPdfModel model)
    {
        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text(model.HospitalName).Bold().FontSize(16).FontColor(Colors.Teal.Darken2);
                    col.Item().Text($"{model.BranchName}  |  Diagnostic Radiology Report ({model.Modality})").FontSize(10).FontColor(Colors.Grey.Darken1);
                    col.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Grey.Lighten2);
                });

                page.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Column(c =>
                        {
                            c.Item().Text($"Patient: {model.PatientName}").Bold();
                            c.Item().Text($"MRN: {model.PatientMrn}");
                            c.Item().Text($"Procedure: {model.ProcedureName}").Bold();
                        });
                        row.RelativeItem().AlignRight().Column(c =>
                        {
                            c.Item().Text($"Order #: {model.OrderNumber}").Bold();
                            c.Item().Text($"Accession #: {model.AccessionNumber}");
                            c.Item().Text($"Finalized: {(model.FinalizedAtUtc.HasValue ? model.FinalizedAtUtc.Value.ToString("yyyy-MM-dd HH:mm") + " UTC" : "Preliminary")}");
                        });
                    });

                    if (!string.IsNullOrWhiteSpace(model.StudyInstanceUid))
                        col.Item().Text($"DICOM StudyInstanceUID: {model.StudyInstanceUid}").FontSize(8).FontColor(Colors.Grey.Darken1);

                    if (model.IsCriticalFinding)
                    {
                        col.Item().Background(Colors.Red.Lighten4).Border(1).BorderColor(Colors.Red.Darken2).Padding(6)
                            .Text("CRITICAL RADIOLOGY FINDING — IMMEDIATE CLINICAL CORRELATION REQUIRED").Bold().FontColor(Colors.Red.Darken2);
                    }

                    if (!string.IsNullOrWhiteSpace(model.ClinicalIndication))
                        col.Item().Text($"Clinical Indication: {model.ClinicalIndication}").Italic();

                    col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                    {
                        c.Item().Text("Findings").Bold().FontColor(Colors.Teal.Darken2);
                        c.Item().Text(model.Findings);
                    });

                    col.Item().Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                    {
                        c.Item().Text("Impression").Bold().FontColor(Colors.Teal.Darken2);
                        c.Item().Text(model.Impression).Bold();
                    });

                    col.Item().PaddingTop(8).Text($"Reporting Radiologist: {model.RadiologistLabel}").SemiBold();
                });

                page.Footer().AlignCenter().Text("Signed Radiology Diagnostic Report — PatientCare Hospital ERP").FontSize(8).FontColor(Colors.Grey.Medium);
            });
        }).GeneratePdf();
    }
}
