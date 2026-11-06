using System;
using System.Collections.Generic;
using System.IO;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// NPOI 生成 xlsx 的小工具。表头样式、列宽、冻结首行统一在这里做，
    /// 各导出接口只管给表头和数据行，不再各写一遍样板代码。
    /// </summary>
    public static class ExcelHelper
    {
        /// <summary>
        /// 生成 xlsx 字节流。
        /// headers：表头文本；rows：每行是与表头等长的单元格值
        /// （null 写空、string 原样、DateTime 输出 yyyy-MM-dd HH:mm:ss、数值类型写数值、其余 ToString）；
        /// colWidths：每列字符宽度，长度不足的列默认 14。
        /// </summary>
        public static byte[] Build(string sheetName, string[] headers, IEnumerable<object[]> rows, int[] colWidths)
        {
            IWorkbook workbook = new XSSFWorkbook();
            ISheet sheet = workbook.CreateSheet(string.IsNullOrEmpty(sheetName) ? "Sheet1" : sheetName);

            // 表头样式：加粗、居中、灰底、下边框
            var headerStyle = workbook.CreateCellStyle();
            var headerFont = workbook.CreateFont();
            headerFont.IsBold = true;
            headerFont.FontHeightInPoints = 11;
            headerStyle.SetFont(headerFont);
            headerStyle.Alignment = HorizontalAlignment.Center;
            headerStyle.VerticalAlignment = VerticalAlignment.Center;
            headerStyle.FillForegroundColor = IndexedColors.Grey25Percent.Index;
            headerStyle.FillPattern = FillPattern.SolidForeground;
            headerStyle.BorderBottom = BorderStyle.Thin;

            IRow headerRow = sheet.CreateRow(0);
            headerRow.HeightInPoints = 22;
            for (int i = 0; i < headers.Length; i++)
            {
                ICell cell = headerRow.CreateCell(i);
                cell.SetCellValue(headers[i]);
                cell.CellStyle = headerStyle;
            }

            int rowIndex = 1;
            if (rows != null)
            {
                foreach (var row in rows)
                {
                    IRow dataRow = sheet.CreateRow(rowIndex++);
                    for (int i = 0; i < headers.Length; i++)
                    {
                        object value = (row != null && i < row.Length) ? row[i] : null;
                        ICell cell = dataRow.CreateCell(i);

                        if (value == null)
                        {
                            cell.SetCellValue("");
                        }
                        else if (value is DateTime)
                        {
                            cell.SetCellValue(((DateTime)value).ToString("yyyy-MM-dd HH:mm:ss"));
                        }
                        else if (value is bool)
                        {
                            cell.SetCellValue((bool)value ? "是" : "否");
                        }
                        else if (value is string)
                        {
                            cell.SetCellValue((string)value);
                        }
                        else if (value is int || value is long || value is short || value is byte
                              || value is double || value is float || value is decimal)
                        {
                            cell.SetCellValue(Convert.ToDouble(value));
                        }
                        else
                        {
                            cell.SetCellValue(value.ToString());
                        }
                    }
                }
            }

            for (int i = 0; i < headers.Length; i++)
            {
                int width = (colWidths != null && i < colWidths.Length) ? colWidths[i] : 14;
                sheet.SetColumnWidth(i, width * 256);
            }

            // 冻结表头，方便滚动查看
            sheet.CreateFreezePane(0, 1);

            using (var ms = new MemoryStream())
            {
                workbook.Write(ms);
                return ms.ToArray();
            }
        }
    }
}
