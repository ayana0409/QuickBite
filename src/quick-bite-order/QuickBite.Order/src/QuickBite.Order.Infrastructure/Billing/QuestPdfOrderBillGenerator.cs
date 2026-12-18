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
        var completedAtVn = completedAt.HasValue ? FormatVietnamTime(completedAt.Value) : "—";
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
                            brand.Item().Text("Nền tảng đặt món & giao hàng").FontSize(9).FontColor(Colors.Grey.Darken1);
                        });

                        row.ConstantItem(220).AlignRight().Column(meta =>
                        {
                            meta.Item().AlignRight().Text("HÓA ĐƠN ĐIỆN TỬ").FontSize(14).Bold().FontColor(Colors.Grey.Darken4);
                            meta.Item().AlignRight().Text($"Mã đơn hàng: {orderCode}").FontSize(10).Bold();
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
                        row.RelativeItem(10).Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(left =>
                        {
                            left.Spacing(3);
                            left.Item().Text("THÔNG TIN KHÁCH HÀNG").FontSize(9).Bold().FontColor(Colors.Grey.Darken2);
                            left.Item().Text($"Người nhận: {order.DeliveryAddress.FullName}");
                            left.Item().Text($"Số điện thoại: {order.DeliveryAddress.PhoneNumber}");
                            left.Item().Text($"Địa chỉ: {FormatAddress(order)}");
                        });

                        row.ConstantItem(12);

                        row.RelativeItem(11).Border(1).BorderColor(Colors.Grey.Lighten2).Padding(10).Column(right =>
                        {
                            right.Spacing(3);
                            right.Item().Text("THÔNG TIN THANH TOÁN").FontSize(9).Bold().FontColor(Colors.Grey.Darken2);
                            right.Item().Text($"Thời gian đặt: {createdAtVn}");
                            right.Item().Text($"Hoàn thành lúc: {completedAtVn}");
                            right.Item().Text($"Phương thức: {FormatPaymentMethod(order.PaymentMethod)}");

                            // Keep long UUID transaction IDs on a single line inside the summary box
                            var transactionId = string.IsNullOrWhiteSpace(order.PaymentTransactionId) ? "—" : order.PaymentTransactionId;
                            right.Item().Text(text =>
                            {
                                text.Span("Mã giao dịch: ");
                                text.Span(transactionId).FontSize(8.5f);
                            });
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
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("STT").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).Text("Món ăn").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("SL").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("Đơn giá").Bold();
                            header.Cell().Background(Colors.Grey.Lighten3).Padding(6).AlignRight().Text("Thành tiền").Bold();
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

                    // Total Section (single-line label and amount)
                    content.Item().AlignRight().Width(280).BorderTop(1.5f).BorderColor(Colors.Grey.Darken2).PaddingTop(8).Row(totalRow =>
                    {
                        totalRow.RelativeItem().Text("Tổng cộng:").Bold().FontSize(11);
                        totalRow.ConstantItem(130).AlignRight().Text(FormatCurrency(order.TotalAmount, order.Currency)).Bold().FontSize(12).FontColor(Colors.Orange.Darken2);
                    });

                    content.Item().PaddingTop(6).Text(
                        "Cảm ơn quý khách đã đặt món tại QuickBite. Chúc quý khách ngon miệng!")
                        .FontSize(9)
                        .Italic()
                        .FontColor(Colors.Grey.Darken1);
                });

                // Reserve clean bottom-right space (~200x60 pt) on the last page for signature & QR stamp
                page.Footer().Height(78).Row(footer =>
                {
                    footer.RelativeItem().AlignBottom().Column(note =>
                    {
                        note.Item().Text("QuickBite").FontSize(8).FontColor(Colors.Grey.Medium);
                        note.Item().Text(t =>
                        {
                            t.Span("Trang ").FontSize(8).FontColor(Colors.Grey.Medium);
                            t.CurrentPageNumber().FontSize(8).FontColor(Colors.Grey.Medium);
                            t.Span(" / ").FontSize(8).FontColor(Colors.Grey.Medium);
                            t.TotalPages().FontSize(8).FontColor(Colors.Grey.Medium);
                        });
                    });

                    footer.ConstantItem(220);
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
            parts.Add($"Phân loại: {item.SelectedVariantName}");
        }

        if (!string.IsNullOrWhiteSpace(item.SelectedToppings))
        {
            try
            {
                var toppings = JsonSerializer.Deserialize<List<string>>(item.SelectedToppings);
                if (toppings is { Count: > 0 })
                {
                    parts.Add($"Thêm: {string.Join(", ", toppings)}");
                }
            }
            catch
            {
                // Ignore malformed legacy toppings JSON and omit from subtitle
            }
        }

        return string.Join(" | ", parts);
    }

    private static string FormatPaymentMethod(PaymentMethod method)
    {
        return method switch
        {
            PaymentMethod.Wallet => "Ví QuickBite",
            PaymentMethod.MockPayment => "Thanh toán trực tuyến",
            _ => method.ToCode()
        };
    }

    private static string FormatCurrency(decimal amount, string currency)
    {
        var unit = string.IsNullOrWhiteSpace(currency) ? "VND" : currency.Trim().ToUpperInvariant();
        if (unit == "VND")
        {
            return $"{amount.ToString("N0", ViCulture)} đ";
        }
        return $"{amount.ToString("N0", ViCulture)} {unit}";
    }
}
