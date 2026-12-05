using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using Wsy.Common.DtoModel;

namespace Wsy.Web.Helper
{
    /// <summary>
    /// 设备与指标配置的 Excel 编解码。
    ///
    /// 只做「表格 ↔ 数据行」的转换，不碰数据库：
    ///   导出/模板 → Build；导入 → Parse，解析完交给 MonitorService.ImportDeviceConfig 校验+写库。
    ///
    /// 列顺序固定，但导入是按「表头文字」找列的，用户调整列顺序不影响；
    /// 唯一硬要求是必须有「设备编号」这一列。
    /// </summary>
    public static class DeviceConfigExcelHelper
    {
        /// <summary>表头（导出、模板、导入共用一份，改名要三处都看）。</summary>
        private static readonly string[] Headers =
        {
            "设备编号", "设备名称", "设备型号", "区域", "安装位置",
            "指标编码", "指标名称", "下限", "上限", "补偿",
            "报警开关", "上报周期(秒)", "设备状态"
        };

        private static readonly int[] Widths = { 16, 24, 16, 14, 24, 14, 14, 10, 10, 10, 12, 14, 12 };

        /// <summary>导出：按数据行生成 xlsx。</summary>
        public static byte[] Build(List<DeviceConfigRow> rows)
        {
            var cells = new List<object[]>();

            foreach (var r in rows ?? new List<DeviceConfigRow>())
            {
                cells.Add(new object[]
                {
                    r.DeviceNo,
                    r.DeviceName,
                    r.DeviceTypeName,
                    r.AreaName,
                    r.InstallAddress,
                    r.TypeCode,
                    r.TypeName,
                    r.MinValue.HasValue ? (object)r.MinValue.Value : "",
                    r.MaxValue.HasValue ? (object)r.MaxValue.Value : "",
                    r.Offset.HasValue ? (object)r.Offset.Value : "",
                    r.AlarmEnabled.HasValue ? (object)(r.AlarmEnabled.Value ? "是" : "否") : "",
                    r.UploadIntervalSeconds.HasValue ? (object)r.UploadIntervalSeconds.Value : "",
                    r.Status.HasValue ? (object)(r.Status.Value == 1 ? "启用" : "停用") : ""
                });
            }

            return ExcelHelper.Build("设备配置", Headers, cells, Widths);
        }

        /// <summary>
        /// 导入模板：表头 + 两行示例。
        /// 示例故意留一行「温湿度两台设备」的形态，让人照着填，不用猜格式。
        /// </summary>
        public static byte[] BuildTemplate()
        {
            var sample = new List<object[]>
            {
                new object[]
                {
                    "1", "1号库房温湿度", "温湿度采集盒", "一号库房", "东墙 2 米高",
                    "temp", "温度", 2, 8, 0, "是", 60, "启用"
                },
                new object[]
                {
                    "1", "", "", "", "",
                    "humi", "湿度", 20, 80, 0, "是", 60, ""
                },
                new object[]
                {
                    "26", "26号库房温湿度", "温湿度采集盒", "三号库房", "",
                    "temp", "温度", 2, 8, 0, "是", 60, "启用"
                }
            };

            byte[] body = ExcelHelper.Build("设备配置", Headers, sample, Widths);
            return AppendNote(body, "填写说明：设备编号必须与设备上报的箱号(BN)一致；同一台设备有多个指标时，"
                                  + "从第二行起只填「设备编号 + 指标编码 + 阈值」，设备和区域信息可以留空（留空表示不修改）；"
                                  + "报警开关填 是/否，设备状态填 启用/停用，留空表示不改。");
        }

        /// <summary>在数据末尾追加一行说明（模板和导出文件都会带，方便现场照着填）。</summary>
        private static byte[] AppendNote(byte[] xlsx, string note)
        {
            using (var input = new MemoryStream(xlsx))
            {
                IWorkbook workbook = new XSSFWorkbook(input);
                ISheet sheet = workbook.GetSheetAt(0);

                int last = sheet.LastRowNum + 2;
                IRow row = sheet.CreateRow(last);

                ICell cell = row.CreateCell(0);
                cell.SetCellValue(note);

                ICellStyle style = workbook.CreateCellStyle();
                IFont font = workbook.CreateFont();
                font.Color = IndexedColors.Grey50Percent.Index;
                style.SetFont(font);
                cell.CellStyle = style;

                using (var output = new MemoryStream())
                {
                    workbook.Write(output);
                    return output.ToArray();
                }
            }
        }

        /// <summary>
        /// 解析上传的 xlsx。返回数据行；表头里找不到「设备编号」时抛异常，
        /// 让调用方把「文件格式不对」直接回给用户，而不是当空文件处理。
        /// </summary>
        public static List<DeviceConfigRow> Parse(Stream stream)
        {
            var rows = new List<DeviceConfigRow>();

            IWorkbook workbook;
            try
            {
                workbook = new XSSFWorkbook(stream);
            }
            catch (Exception)
            {
                throw new InvalidOperationException("文件无法读取，请确认是 .xlsx 格式（不支持旧版 .xls）");
            }

            if (workbook.NumberOfSheets == 0) return rows;

            ISheet sheet = workbook.GetSheetAt(0);
            if (sheet == null || sheet.LastRowNum < 1) return rows;

            var formatter = new DataFormatter();

            // 表头 → 列号
            IRow headerRow = sheet.GetRow(0);
            if (headerRow == null) throw new InvalidOperationException("第一行必须是表头");

            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < headerRow.LastCellNum; i++)
            {
                string text = GetText(formatter, headerRow.GetCell(i)).Trim();
                if (text.Length > 0 && !map.ContainsKey(text)) map[text] = i;
            }

            if (!map.ContainsKey("设备编号"))
            {
                throw new InvalidOperationException("表头里找不到「设备编号」列，请用系统提供的模板另存后填写");
            }

            for (int i = 1; i <= sheet.LastRowNum; i++)
            {
                IRow row = sheet.GetRow(i);

                // 整行空白跳过（Excel 末尾常有这种空行）
                if (row == null || IsBlankRow(formatter, row)) continue;

                // 说明行（模板末尾的灰字）直接跳过
                string first = GetCellText(formatter, row, map, "设备编号");
                if (first.StartsWith("填写说明", StringComparison.Ordinal)) continue;

                var item = new DeviceConfigRow
                {
                    RowNo = i + 1,   // Excel 里看到的是 1 基行号
                    DeviceNo = first,
                    DeviceName = GetCellText(formatter, row, map, "设备名称"),
                    DeviceTypeName = GetCellText(formatter, row, map, "设备型号"),
                    AreaName = GetCellText(formatter, row, map, "区域"),
                    InstallAddress = GetCellText(formatter, row, map, "安装位置"),
                    TypeCode = GetCellText(formatter, row, map, "指标编码"),
                    TypeName = GetCellText(formatter, row, map, "指标名称"),
                    MinValue = ParseDecimal(GetCellText(formatter, row, map, "下限")),
                    MaxValue = ParseDecimal(GetCellText(formatter, row, map, "上限")),
                    Offset = ParseDecimal(GetCellText(formatter, row, map, "补偿")),
                    AlarmEnabled = ParseBool(GetCellText(formatter, row, map, "报警开关")),
                    UploadIntervalSeconds = ParseInt(GetCellText(formatter, row, map, "上报周期(秒)")),
                    Status = ParseStatus(GetCellText(formatter, row, map, "设备状态"))
                };

                // 只剩空壳的行（比如只有一台设备但指标没填）也保留，导入时会当「只维护设备信息」
                if (string.IsNullOrWhiteSpace(item.DeviceNo)) continue;

                rows.Add(item);
            }

            return rows;
        }

        #region 单元格取值

        private static string GetText(DataFormatter formatter, ICell cell)
        {
            if (cell == null) return "";

            // 数值单元格被 FormatCellValue 转成文本，避免 8 变成 8.0
            return formatter.FormatCellValue(cell) ?? "";
        }

        private static string GetCellText(DataFormatter formatter, IRow row, Dictionary<string, int> map, string header)
        {
            int index;
            if (!map.TryGetValue(header, out index)) return "";

            return GetText(formatter, row.GetCell(index)).Trim();
        }

        private static bool IsBlankRow(DataFormatter formatter, IRow row)
        {
            for (int i = 0; i < row.LastCellNum; i++)
            {
                if (GetText(formatter, row.GetCell(i)).Trim().Length > 0) return false;
            }
            return true;
        }

        private static decimal? ParseDecimal(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            decimal value;
            if (decimal.TryParse(raw.Trim(), out value)) return value;

            // 全角数字、带单位（如 "8℃"）这类现场手填的写法，取前面的数字部分
            string digits = new string(raw.Trim().TakeWhile(c => char.IsDigit(c) || c == '-' || c == '.' || c == '+').ToArray());
            if (decimal.TryParse(digits, out value)) return value;

            return null;
        }

        private static int? ParseInt(string raw)
        {
            decimal? value = ParseDecimal(raw);
            if (!value.HasValue) return null;
            return (int)Math.Round(value.Value);
        }

        private static bool? ParseBool(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string text = raw.Trim().ToLowerInvariant();
            if (text == "1" || text == "是" || text == "开" || text == "true" || text == "y" || text == "yes") return true;
            if (text == "0" || text == "否" || text == "关" || text == "false" || text == "n" || text == "no") return false;

            return null;
        }

        private static int? ParseStatus(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;

            string text = raw.Trim();
            if (text == "1" || text == "启用" || text == "正常") return 1;
            if (text == "0" || text == "停用" || text == "禁用") return 0;

            return null;
        }

        #endregion
    }
}
