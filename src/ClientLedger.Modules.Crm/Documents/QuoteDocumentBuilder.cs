using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClientLedger.Foundation.Platform;
using ClientLedger.Modules.Crm.Domain;

namespace ClientLedger.Modules.Crm.Documents;

public sealed class QuoteDocumentBuilder(AppInfo appInfo, IClock clock)
{
    private static readonly FontFamily BodyFont = new("Microsoft YaHei UI");
    private static readonly Brush LineBrush = new SolidColorBrush(Color.FromRgb(190, 190, 190));
    private static readonly Brush HeaderBrush = new SolidColorBrush(Color.FromRgb(242, 239, 233));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(110, 110, 110));

    public FlowDocument Build(QuoteView view, Customer? customer, CompanyProfile? profile = null)
    {
        var document = new FlowDocument
        {
            PageWidth = 793.7,
            PageHeight = 1122.5,
            PagePadding = new Thickness(48),
            ColumnWidth = double.PositiveInfinity,
            FontFamily = BodyFont,
            FontSize = 11.5,
            Foreground = Brushes.Black
        };

        document.Blocks.Add(BuildHeader(view, profile));
        document.Blocks.Add(BuildCustomerBlock(view, customer));
        document.Blocks.Add(BuildLinesTable(view));
        document.Blocks.Add(BuildTotals(view));
        document.Blocks.Add(BuildNote(view));
        document.Blocks.Add(BuildSignature());
        document.Blocks.Add(BuildFooter(view, profile));
        return document;
    }

    private Section BuildHeader(QuoteView view, CompanyProfile? profile)
    {
        var title = new Paragraph
        {
            Margin = new Thickness(0, 0, 0, 2)
        };
        title.Inlines.Add(new Run("报价单")
        {
            FontSize = 26,
            FontWeight = FontWeights.SemiBold,
            Foreground = Brushes.Black
        });

        var company = new Paragraph
        {
            Margin = new Thickness(0, 4, 0, 0),
            FontSize = 10.5
        };
        var companyName = string.IsNullOrWhiteSpace(profile?.CompanyName) ? appInfo.Company : profile.CompanyName;
        company.Inlines.Add(new Run(companyName)
        {
            FontSize = 11.5,
            FontWeight = FontWeights.SemiBold
        });

        var contactParts = new List<string>();
        AddIfPresent(contactParts, profile?.Phone);
        AddIfPresent(contactParts, profile?.Email);
        AddIfPresent(contactParts, profile?.Address);
        if (contactParts.Count > 0)
        {
            company.Inlines.Add(new LineBreak());
            company.Inlines.Add(new Run(string.Join(" · ", contactParts))
            {
                Foreground = MutedBrush
            });
        }

        var bankParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(profile?.TaxNumber))
        {
            bankParts.Add($"税号：{profile.TaxNumber}");
        }

        if (!string.IsNullOrWhiteSpace(profile?.BankName))
        {
            bankParts.Add($"开户行：{profile.BankName}");
        }

        if (!string.IsNullOrWhiteSpace(profile?.BankAccount))
        {
            bankParts.Add($"账号：{profile.BankAccount}");
        }

        if (bankParts.Count > 0)
        {
            company.Inlines.Add(new LineBreak());
            company.Inlines.Add(new Run(string.Join(" · ", bankParts))
            {
                Foreground = MutedBrush
            });
        }

        var headerTable = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0)
        };
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });
        headerTable.Columns.Add(new TableColumn { Width = new GridLength(150) });

        var group = new TableRowGroup();
        var row = new TableRow();
        var leftCell = new TableCell
        {
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0)
        };
        leftCell.Blocks.Add(title);
        leftCell.Blocks.Add(company);
        row.Cells.Add(leftCell);

        var rightCell = new TableCell
        {
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0)
        };
        var logo = BuildLogo(profile?.LogoPath);
        if (logo is not null)
        {
            rightCell.Blocks.Add(logo);
        }

        row.Cells.Add(rightCell);
        group.Rows.Add(row);
        headerTable.RowGroups.Add(group);

        var meta = new Paragraph
        {
            Margin = new Thickness(0, 8, 0, 0),
            FontSize = 10.5
        };
        meta.Inlines.Add(new Run($"单号：{view.Quote.Number}    日期：{Formats.Day(view.Quote.CreatedUtc)}    状态：{view.Quote.StatusText}")
        {
            Foreground = MutedBrush
        });
        meta.Inlines.Add(new LineBreak());
        meta.Inlines.Add(new Run($"有效期至：{view.Quote.ValidUntilText}    生成时间：{Formats.Moment(clock.UtcNow)}")
        {
            Foreground = MutedBrush
        });

        var section = new Section();
        section.Blocks.Add(headerTable);
        section.Blocks.Add(meta);
        return section;
    }

    private Table BuildCustomerBlock(QuoteView view, Customer? customer)
    {
        var table = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 18, 0, 0)
        };
        table.Columns.Add(new TableColumn { Width = new GridLength(86) });
        table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

        var group = new TableRowGroup();
        AddInfoRow(group, "客户", customer?.Name ?? view.Quote.CustomerName);
        if (!string.IsNullOrWhiteSpace(customer?.Phone))
        {
            AddInfoRow(group, "电话", customer.Phone);
        }

        if (!string.IsNullOrWhiteSpace(customer?.Email))
        {
            AddInfoRow(group, "邮箱", customer.Email);
        }

        if (!string.IsNullOrWhiteSpace(customer?.Address))
        {
            AddInfoRow(group, "地址", customer.Address);
        }

        table.RowGroups.Add(group);
        return table;
    }

    private Table BuildLinesTable(QuoteView view)
    {
        var table = new Table
        {
            CellSpacing = 0,
            Margin = new Thickness(0, 16, 0, 0)
        };

        var widths = new[] { 34, 190, 100, 52, 46, 78, 56, 86 };
        foreach (var width in widths)
        {
            table.Columns.Add(new TableColumn { Width = new GridLength(width) });
        }

        var group = new TableRowGroup();
        group.Rows.Add(BuildHeaderRow());
        var index = 1;
        foreach (var line in view.Lines)
        {
            group.Rows.Add(BuildLineRow(index++, line));
        }

        table.RowGroups.Add(group);
        return table;
    }

    private Paragraph BuildTotals(QuoteView view)
    {
        var paragraph = new Paragraph
        {
            TextAlignment = TextAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0),
            FontSize = 11
        };

        paragraph.Inlines.Add(new Run($"小计：{Formats.Money(view.Totals.Subtotal)}"));
        paragraph.Inlines.Add(new LineBreak());
        paragraph.Inlines.Add(new Run($"整单折扣：{Formats.Money(view.Totals.OrderDiscount)}"));
        paragraph.Inlines.Add(new LineBreak());
        paragraph.Inlines.Add(new Run($"税额：{Formats.Money(view.Totals.Tax)}"));
        paragraph.Inlines.Add(new LineBreak());
        paragraph.Inlines.Add(new Run($"含税合计：{Formats.Money(view.Totals.Total)}")
        {
            FontSize = 15,
            FontWeight = FontWeights.SemiBold
        });

        return paragraph;
    }

    private Paragraph BuildNote(QuoteView view)
    {
        var paragraph = new Paragraph
        {
            Margin = new Thickness(0, 18, 0, 0),
            FontSize = 10.5
        };

        if (!string.IsNullOrWhiteSpace(view.Quote.Note))
        {
            paragraph.Inlines.Add(new Run("备注：") { FontWeight = FontWeights.SemiBold });
            paragraph.Inlines.Add(new Run(view.Quote.Note));
        }
        else
        {
            paragraph.Inlines.Add(new Run(" "));
        }

        return paragraph;
    }

    private Paragraph BuildSignature() => new(new Run("客户确认：________________        日期：________________"))
    {
        Margin = new Thickness(0, 42, 0, 0),
        FontSize = 11
    };

    private Paragraph BuildFooter(QuoteView view, CompanyProfile? profile)
    {
        var footer = string.IsNullOrWhiteSpace(profile?.FooterNote)
            ? $"本报价由 {appInfo.ProductName} {appInfo.DisplayVersion} 生成 · {view.Quote.Number}"
            : $"{profile.FooterNote} · {view.Quote.Number}";

        return new Paragraph(new Run(footer))
        {
            Margin = new Thickness(0, 28, 0, 0),
            FontSize = 9,
            Foreground = MutedBrush,
            TextAlignment = TextAlignment.Center
        };
    }

    private static BlockUIContainer? BuildLogo(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();

            return new BlockUIContainer(new Image
            {
                Source = bitmap,
                Width = 130,
                Height = 64,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right
            });
        }
        catch
        {
            return null;
        }
    }

    private static void AddIfPresent(ICollection<string> values, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            values.Add(value);
        }
    }

    private static void AddInfoRow(TableRowGroup group, string label, string value)
    {
        var row = new TableRow();
        row.Cells.Add(BuildCell(label, TextAlignment.Left, FontWeights.SemiBold, Brushes.Transparent));
        row.Cells.Add(BuildCell(value, TextAlignment.Left, FontWeights.Normal, Brushes.Transparent));
        group.Rows.Add(row);
    }

    private static TableRow BuildHeaderRow()
    {
        var row = new TableRow();
        row.Cells.Add(BuildCell("序号", TextAlignment.Center, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("项目", TextAlignment.Left, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("规格", TextAlignment.Left, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("数量", TextAlignment.Right, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("单位", TextAlignment.Center, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("单价", TextAlignment.Right, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("折扣", TextAlignment.Right, FontWeights.SemiBold, HeaderBrush));
        row.Cells.Add(BuildCell("小计", TextAlignment.Right, FontWeights.SemiBold, HeaderBrush));
        return row;
    }

    private static TableRow BuildLineRow(int index, QuoteLine line)
    {
        var row = new TableRow();
        row.Cells.Add(BuildCell(index.ToString(), TextAlignment.Center, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(line.Name, TextAlignment.Left, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(line.Spec, TextAlignment.Left, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(Formats.Number(line.Quantity), TextAlignment.Right, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(line.Unit, TextAlignment.Center, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(Formats.Money(line.UnitPrice), TextAlignment.Right, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(Formats.Percent(line.DiscountPercent), TextAlignment.Right, FontWeights.Normal, Brushes.Transparent));
        row.Cells.Add(BuildCell(Formats.Money(line.LineTotal), TextAlignment.Right, FontWeights.Normal, Brushes.Transparent));
        return row;
    }

    private static TableCell BuildCell(string text, TextAlignment alignment, FontWeight weight, Brush background) =>
        new(new Paragraph(new Run(text))
        {
            Margin = new Thickness(0),
            FontSize = 10.5,
            FontWeight = weight,
            TextAlignment = alignment
        })
        {
            BorderBrush = LineBrush,
            BorderThickness = new Thickness(0.5),
            Padding = new Thickness(4, 3, 4, 3),
            Background = background
        };
}