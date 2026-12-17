using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QuickBite.Order.Domain.Enums;
using QuickBite.Order.Domain.Orders.Billing;
using QuickBite.Order.Domain.Orders.Entities;
using OrderAggregate = QuickBite.Order.Domain.Orders.AggregateRoots.Order;

namespace QuickBite.Order.Infrastructure.Billing;

/// <summary>
/// Generates an A4 electronic receipt PDF for a completed order using QuestPDF,
/// reserving a dedicated signature zone at the bottom-right of the last page for QuickSign PAdES stamping.
/// </summary>
public class QuestPdfOrderBillGenerator : IOrderBillPdfGenerator
{
    private static readonly TimeSpan VietnamUtcOffset = TimeSpan.FromHours(7);
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");

    static QuestPdfOrderBillGenerator()
    {
        QuestPDF.Settings.License = LicenseType.Community;
    }

    public byte[] GeneratePdf(OrderAggregate order)
    {
        ArgumentNullException.ThrowIfNull(order);

        var createdAtVn = FormatVietnamTime(order.CreationTime == default ? DateTime.UtcNow : order.CreationTime);
        var completedAt = order.GetEffectiveCompletedAt();
        var completedAtVn = completedAt.HasValue ? FormatVietnamTime(completedAt.Value) : "N/A";
        var orderCode = string.IsNullOrWhiteSpace(order.OrderCode)
            ? order.Id.ToString("N")[..8].ToUpperInvariant()
            : order.OrderCode;

        var items = order.OrderItems?.ToList() ?? [];

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(32);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x.FontSize(10).FontFamily("Lato"));

                page.Header().Column(header =>
                {
                    header.Item().Row(row =>
                    {
                        row.RelativeItem().Column(brand =>
                        {
                            brand.Item().Text("QUICKBITE").FontSize(20).Bold().FontColor(Colors.Orange.Darken2);
                            brand.Item().Text("Food Delivery & Digital Receipt Platform").FontSize(9).FontColor(Colors.Grey.Darken1);
                        });

                        row.ConstantItem(220).AlignRight().Column(meta =>
                        {
                            meta.Item().AlignRight().Text("ELECTRONIC RECEIPT").FontSize(14).Bold().FontColor(Colors.Grey.Darken4);
                            meta.Item().AlignRight().Text("HÓA ĐƠN ĐIỆN TỬ").FontSize(10).SemiBold().FontColor(Colors.Grey.Darken2);
                            meta.Item().AlignRight().Text($"Order Code: {orderCode}").FontSize(10).Bold();
                        });
                    });

                    header.Item().PaddingTop(8).LineHorizontal(1.5f).LineColor(Colors.Orange.Darken2);
                });

                page.Content().PaddingVertical(14).Column(content =>
                {
                    content.Spacing(12);

                    // Order & Payment Summary
                    content.Item().Row(row =>
                    {
                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(left =>
                        {
                            left.Spacing(3);
                            left.Item().Text("CUSTOMER & DELIVERY / KHÁCH HÀNG").FontSize(9).Bold().FontColor(Colors.Grey.Darken2);
                            left.Item().Text($"Receiver: {order.DeliveryAddress.FullName}");
                            left.Item().Text($"Phone: {order.DeliveryAddress.PhoneNumber}");
                            left.Item().Text($"Address: {FormatAddress(order)}");
                        });

                        row.ConstantItem(12);

                        row.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(right =>
                        {
                            right.Spacing(3);
                            right.Item().Text("PAYMENT & TIMELINE / THANH TOÁN").FontSize(9).Bold().FontColor(Colors.Grey.Darken2);
                            right.Item().Text($"Created (UTC+7): {createdAtVn}");
                            right.Item().Text($"Completed (UTC+7): {completedAtVn}");
                            right.Item().Text($"Payment Method: {order.PaymentMethod.ToCode()}");
                            right.Item().Text($"Transaction ID: {(string.IsNullOrWhiteSpace(order.PaymentTransactionId) ? "N/A" : order.PaymentTransactionId)}");
                        });
                    });

                    // Order Items Table
                    content.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(32);
                            columns.RelativeColumn(4);
                            columns.ConstantColumn(45);
                            columns.ConstantColumn(95);
                            columns.ConstantColumn(105);
                        });

                        table.Header(header =>
                        {
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("#").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("Item / Món ăn").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("Qty").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("Unit Price").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("Amount").Bold();
                        });

                        for (int i = 0; i < items.Count; i++)
                        {
                            var item = items[i];
                            var lineTotal = item.Quantity * item.UnitPrice;
                            var description = FormatItemDescription(item);

                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6).Text((i + 1).ToString());
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6).Column(itemCol =>
                            {
                                itemCol.Item().Text(item.ItemName).SemiBold();
                                if (!string.IsNullOrWhiteSpace(description))
                                {
                                    itemCol.Item().Text(description).FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                                }
                            });
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6).AlignRight().Text(item.Quantity.ToString());
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6).AlignRight().Text(FormatCurrency(item.UnitPrice, order.Currency));
                            table.Cell().BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(6).AlignRight().Text(FormatCurrency(lineTotal, order.Currency));
                        }
                    });

                    // Total Section
                    content.Item().AlignRight().Width(260).BorderTop(1.5f).BorderColor(Colors.Grey.Darken2).PaddingTop(8).Row(totalRow =>
                    {
                        totalRow.RelativeItem().Text("TOTAL AMOUNT / TỔNG CỘNG:").Bold().FontSize(11);
                        totalRow.ConstantItem(110).AlignRight().Text(FormatCurrency(order.TotalAmount, order.Currency)).Bold().FontSize(12).FontColor(Colors.Orange.Darken2);
                    });

                    content.Item().PaddingTop(6).Text(
                        "This electronic receipt is issued after the order completion and refund cutoff window. " +
                        "Authenticity is protected by a QuickSign PAdES-BES digital signature.")
                        .FontSize(8.5f)
                        .Italic()
                        .FontColor(Colors.Grey.Darken1);
                });

                // Reserve bottom-right space (~200x60 pt) on the last page for QuickSign signature stamp & QR code
                page.Footer().Height(78).Row(footer =>
                {
                    footer.RelativeItem().AlignBottom().Column(note =>
                    {
                        note.Item().Text("QuickBite Platform — Automated Billing").FontSize(8).FontColor(Colors.Grey.Medium);
                        note.Item().Text(t =>
                        {
                            t.Span("Page ").FontSize(8).FontColor(Colors.Grey.Medium);
                            t.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium);
                            t.Span(" / ").FontSize(8).FontColor(Colors.Grey.Medium);
                            t.TotalPages().FontSize(8).FontColor(Colors.Grey.Medium);
                        });
                    });

                    footer.ConstantItem(220).AlignBottom().AlignRight()
                        .Text("Digital Signature & QR Zone (QuickSign)")
                        .FontSize(7.5f)
                        .FontColor(Colors.Grey.Lighten1);
                });
            });
        }).GeneratePdf();
    }

    private static string FormatVietnamTime(DateTime utcTime)
    {
        var normalizedUtc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
        return normalizedUtc.Add(VietnamUtcOffset).ToString("dd/MM/yyyy HH:mm:ss", ViCulture);
    }

    private static string FormatAddress(OrderAggregate order)
    {
        var addr = order.DeliveryAddress;
        var parts = new[] { addr.AddressLine, addr.Ward, addr.District, addr.Province }
            .Where(p => !string.IsNullOrWhiteSpace(p));
        return string.Join(", ", parts);
    }

    private static string FormatItemDescription(OrderItem item)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(item.SelectedVariantName))
        {
            parts.Add($"Variant: {item.SelectedVariantName}");
        }

        if (!string.IsNullOrWhiteSpace(item.SelectedToppings))
        {
            try
            {
                var toppings = JsonSerializer.Deserialize<List<string>>(item.SelectedToppings);
                if (toppings is { Count: > 0 })
                {
                    parts.Add($"Toppings: {string.Join(", ", toppings)}");
                }
            }
            catch
            {
                // Ignore malformed legacy toppings JSON and omit from subtitle
            }
        }

        return string.Join(" | ", parts);
    }

    private static string FormatCurrency(decimal amount, string currency)
    {
        var unit = string.IsNullOrWhiteSpace(currency) ? "VND" : currency.Trim().ToUpperInvariant();
        return $"{amount.ToString("N0", ViCulture)} {unit}";
    }
}
