using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using LiveCharts;
using LiveCharts.Wpf;
using Microsoft.Win32;

namespace _2026_WpfApp06
{
    public partial class MainWindow : Window
    {
        private List<UnderpassData> allUnderpassList = new List<UnderpassData>();
        private List<UnderpassData> filteredList = new List<UnderpassData>();
        private bool isUpdatingFilters = false;

        public MainWindow()
        {
            InitializeComponent();
            ChartDataComboBox.SelectedIndex = 0;
            ChartStyleComboBox.SelectedIndex = 0;
        }

        private async void GetAqiButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string fileName = UrlTextBox.Text.Trim();

                if (string.IsNullOrWhiteSpace(fileName))
                {
                    MessageBox.Show("請輸入 JSON 檔案名稱。");
                    return;
                }

                string filePath = Path.IsPathRooted(fileName)
                    ? fileName
                    : Path.Combine(AppContext.BaseDirectory, fileName);

                if (!File.Exists(filePath))
                {
                    MessageBox.Show(
                        "找不到 JSON 檔案：\n" + filePath,
                        "檔案錯誤",
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                string json = await File.ReadAllTextAsync(filePath);

                using JsonDocument document = JsonDocument.Parse(json);

                JsonElement dataArray = GetDataArray(document.RootElement);

                allUnderpassList.Clear();

                foreach (JsonElement item in dataArray.EnumerateArray())
                {
                    string rawLength = GetValue(item, "橋梁總長[公尺]");
                    double lengthNum = GetNumber(rawLength);

                    UnderpassData data = new UnderpassData
                    {
                        Number = GetValue(item, "編號"),
                        Name = GetValue(item, "地下道名稱"),
                        District = GetValue(item, "所在區鄉"),
                        Road = GetValue(item, "道路等級"),
                        Route = GetValue(item, "路線"),
                        Year = GetValue(item, "竣工年"),
                        Month = GetValue(item, "竣工月"),
                        Length = rawLength,
                        LengthValue = lengthNum,
                        LengthDisplay = lengthNum > 0 ? FormatLength(lengthNum) : "",
                        MaxWidth = GetValue(item, "最大淨寬[公尺]"),
                        MinWidth = GetValue(item, "最小淨寬[公尺]"),
                        Object = GetValue(item, "跨越物體"),
                        Structure = GetValue(item, "結構型式")
                    };

                    allUnderpassList.Add(data);
                }

                InitializeFilters();
                ApplyFilter();

                MessageBox.Show(
                    "資料載入完成，共 " + allUnderpassList.Count + " 筆資料。",
                    "完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "資料載入失敗：\n" + ex.Message,
                    "錯誤",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void InitializeFilters()
        {
            isUpdatingFilters = true;

            DistrictFilterComboBox.Items.Clear();
            DistrictFilterComboBox.Items.Add("全部");
            foreach (var district in allUnderpassList
                .Where(x => !string.IsNullOrWhiteSpace(x.District))
                .Select(x => x.District)
                .Distinct()
                .OrderBy(x => x))
            {
                DistrictFilterComboBox.Items.Add(district);
            }
            DistrictFilterComboBox.SelectedIndex = 0;

            StructureFilterComboBox.Items.Clear();
            StructureFilterComboBox.Items.Add("全部");
            foreach (var structure in allUnderpassList
                .Where(x => !string.IsNullOrWhiteSpace(x.Structure))
                .Select(x => x.Structure)
                .Distinct()
                .OrderBy(x => x))
            {
                StructureFilterComboBox.Items.Add(structure);
            }
            StructureFilterComboBox.SelectedIndex = 0;

            KeywordTextBox.Text = "";

            isUpdatingFilters = false;
        }

        private void Filter_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (!isUpdatingFilters)
            {
                ApplyFilter();
            }
        }

        private void KeywordTextBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (!isUpdatingFilters)
            {
                ApplyFilter();
            }
        }

        private void ResetButton_Click(object sender, RoutedEventArgs e)
        {
            if (allUnderpassList.Count == 0)
            {
                return;
            }

            isUpdatingFilters = true;
            DistrictFilterComboBox.SelectedIndex = 0;
            StructureFilterComboBox.SelectedIndex = 0;
            KeywordTextBox.Text = "";
            isUpdatingFilters = false;

            ApplyFilter();
        }

        private void ApplyFilter()
        {
            IEnumerable<UnderpassData> query = allUnderpassList;

            string selectedDistrict = DistrictFilterComboBox.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedDistrict) && selectedDistrict != "全部")
            {
                query = query.Where(x => x.District == selectedDistrict);
            }

            string selectedStructure = StructureFilterComboBox.SelectedItem as string;
            if (!string.IsNullOrEmpty(selectedStructure) && selectedStructure != "全部")
            {
                query = query.Where(x => x.Structure == selectedStructure);
            }

            string keyword = KeywordTextBox.Text.Trim();
            if (!string.IsNullOrEmpty(keyword))
            {
                query = query.Where(x =>
                    (!string.IsNullOrEmpty(x.Name) && x.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(x.Route) && x.Route.Contains(keyword, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(x.Object) && x.Object.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                );
            }

            filteredList = query.ToList();

            AqiDataGrid.ItemsSource = null;
            AqiDataGrid.ItemsSource = filteredList;

            ShowStatistics();
            ShowChart();
        }

        private void ExportButton_Click(object sender, RoutedEventArgs e)
        {
            if (filteredList == null || filteredList.Count == 0)
            {
                MessageBox.Show("目前沒有可匯出的資料。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 有選取特定列就匯出選取的，否則匯出目前篩選後的全部資料
            List<UnderpassData> dataToExport;
            if (AqiDataGrid.SelectedItems.Count > 0)
            {
                dataToExport = AqiDataGrid.SelectedItems.Cast<UnderpassData>().ToList();
            }
            else
            {
                dataToExport = filteredList;
            }

            SaveFileDialog saveDialog = new SaveFileDialog
            {
                Title = "儲存部分資料",
                Filter = "CSV 檔案 (*.csv)|*.csv|JSON 檔案 (*.json)|*.json",
                FileName = "台南市地下道_匯出資料",
                DefaultExt = ".csv"
            };

            if (saveDialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                string ext = Path.GetExtension(saveDialog.FileName).ToLowerInvariant();

                if (ext == ".json")
                {
                    SaveAsJson(saveDialog.FileName, dataToExport);
                }
                else
                {
                    SaveAsCsv(saveDialog.FileName, dataToExport);
                }

                MessageBox.Show(
                    $"已成功匯出 {dataToExport.Count} 筆資料至：\n{saveDialog.FileName}",
                    "匯出完成",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "匯出失敗：\n" + ex.Message,
                    "錯誤",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void SaveAsCsv(string filePath, List<UnderpassData> dataList)
        {
            StringBuilder sb = new StringBuilder();

            sb.AppendLine("編號,地下道名稱,所在行政區,道路等級,路線,竣工年,竣工月,橋梁總長(公尺),最大淨寬(公尺),最小淨寬(公尺),跨越物體,結構型式");

            foreach (var item in dataList)
            {
                string[] fields =
                {
                    EscapeCsv(item.Number),
                    EscapeCsv(item.Name),
                    EscapeCsv(item.District),
                    EscapeCsv(item.Road),
                    EscapeCsv(item.Route),
                    EscapeCsv(item.Year),
                    EscapeCsv(item.Month),
                    EscapeCsv(item.LengthValue > 0 ? item.LengthValue.ToString("0.##", CultureInfo.InvariantCulture) : ""),
                    EscapeCsv(item.MaxWidth),
                    EscapeCsv(item.MinWidth),
                    EscapeCsv(item.Object),
                    EscapeCsv(item.Structure)
                };

                sb.AppendLine(string.Join(",", fields));
            }

            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private string EscapeCsv(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "";
            }

            if (value.Contains(",") || value.Contains("\"") || value.Contains("\n"))
            {
                return "\"" + value.Replace("\"", "\"\"") + "\"";
            }

            return value;
        }

        private void SaveAsJson(string filePath, List<UnderpassData> dataList)
        {
            var exportObjects = dataList.Select(x => new Dictionary<string, string>
            {
                { "編號", x.Number },
                { "地下道名稱", x.Name },
                { "所在區鄉", x.District },
                { "道路等級", x.Road },
                { "路線", x.Route },
                { "竣工年", x.Year },
                { "竣工月", x.Month },
                { "橋梁總長[公尺]", x.LengthValue > 0 ? x.LengthValue.ToString("0.##", CultureInfo.InvariantCulture) : "" },
                { "最大淨寬[公尺]", x.MaxWidth },
                { "最小淨寬[公尺]", x.MinWidth },
                { "跨越物體", x.Object },
                { "結構型式", x.Structure }
            }).ToList();

            var options = new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            };

            string json = JsonSerializer.Serialize(exportObjects, options);
            File.WriteAllText(filePath, json, Encoding.UTF8);
        }

        private JsonElement GetDataArray(JsonElement root)
        {
            if (root.ValueKind == JsonValueKind.Array)
            {
                return root;
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("data", out JsonElement data) &&
                    data.ValueKind == JsonValueKind.Array)
                {
                    return data;
                }

                if (root.TryGetProperty("records", out JsonElement records) &&
                    records.ValueKind == JsonValueKind.Array)
                {
                    return records;
                }
            }

            throw new Exception("JSON 格式錯誤，找不到資料陣列。");
        }

        private string GetValue(JsonElement item, string propertyName)
        {
            if (item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty(propertyName, out JsonElement value))
            {
                if (value.ValueKind == JsonValueKind.Null)
                {
                    return "";
                }

                return value.ToString();
            }

            return "";
        }

        private double GetNumber(string value)
        {
            if (double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double result))
            {
                return result;
            }

            if (double.TryParse(
                value,
                NumberStyles.Float,
                CultureInfo.CurrentCulture,
                out result))
            {
                return result;
            }

            return 0;
        }

        private static string FormatLength(double value)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture) + " 公尺";
        }

        private void ShowStatistics()
        {
            TotalCountText.Text = filteredList.Count.ToString();

            int districtCount = filteredList
                .Where(x => !string.IsNullOrWhiteSpace(x.District))
                .Select(x => x.District)
                .Distinct()
                .Count();

            DistrictCountText.Text = districtCount.ToString();

            var lengths = filteredList
                .Select(x => x.LengthValue)
                .Where(x => x > 0)
                .ToList();

            double averageLength = lengths.Count > 0
                ? lengths.Average()
                : 0;

            AverageLengthText.Text = FormatLength(averageLength);
        }

        private void ChartOption_SelectionChanged(
            object sender,
            SelectionChangedEventArgs e)
        {
            if (filteredList != null && filteredList.Count > 0)
            {
                ShowChart();
            }
        }

        private void ShowChart()
        {
            if (ChartDataComboBox.SelectedIndex < 0 || ChartStyleComboBox.SelectedIndex < 0)
            {
                return;
            }

            AqiChart.Series.Clear();
            AqiChart.AxisX.Clear();
            AqiChart.AxisY.Clear();
            AqiPieChart.Series.Clear();

            string[] labels;
            double[] values;
            bool isLengthMetric = false;

            switch (ChartDataComboBox.SelectedIndex)
            {
                case 0:
                    ChartTitleText.Text = "地下道長度排行";
                    isLengthMetric = true;

                    var topLength = filteredList
                        .Where(x => x.LengthValue > 0)
                        .OrderByDescending(x => x.LengthValue)
                        .Take(15)
                        .ToList();

                    labels = topLength.Select(x => x.Name).ToArray();
                    values = topLength.Select(x => x.LengthValue).ToArray();
                    break;

                case 1:
                    ChartTitleText.Text = "行政區地下道數量";

                    var districtCount = filteredList
                        .Where(x => !string.IsNullOrWhiteSpace(x.District))
                        .GroupBy(x => x.District)
                        .OrderByDescending(x => x.Count())
                        .ToList();

                    labels = districtCount.Select(x => x.Key).ToArray();
                    values = districtCount.Select(x => (double)x.Count()).ToArray();
                    break;

                case 2:
                    ChartTitleText.Text = "行政區地下道總長度";
                    isLengthMetric = true;

                    var districtLength = filteredList
                        .Where(x => !string.IsNullOrWhiteSpace(x.District))
                        .GroupBy(x => x.District)
                        .Select(x => new
                        {
                            District = x.Key,
                            TotalLength = x.Sum(y => y.LengthValue)
                        })
                        .OrderByDescending(x => x.TotalLength)
                        .ToList();

                    labels = districtLength.Select(x => x.District).ToArray();
                    values = districtLength.Select(x => x.TotalLength).ToArray();
                    break;

                case 3:
                    ChartTitleText.Text = "地下道結構型式";

                    var structureCount = filteredList
                        .Where(x => !string.IsNullOrWhiteSpace(x.Structure))
                        .GroupBy(x => x.Structure)
                        .OrderByDescending(x => x.Count())
                        .ToList();

                    labels = structureCount.Select(x => x.Key).ToArray();
                    values = structureCount.Select(x => (double)x.Count()).ToArray();
                    break;

                default:
                    return;
            }

            if (labels.Length == 0)
            {
                return;
            }

            Func<double, string> valueFormatter = isLengthMetric
                ? val => FormatLength(val)
                : val => val.ToString("0.##", CultureInfo.InvariantCulture);

            int chartStyle = ChartStyleComboBox.SelectedIndex;

            if (chartStyle == 2) // 圓餅圖
            {
                AqiChart.Visibility = Visibility.Collapsed;
                AqiPieChart.Visibility = Visibility.Visible;

                SeriesCollection pieSeries = new SeriesCollection();
                for (int i = 0; i < labels.Length; i++)
                {
                    pieSeries.Add(new PieSeries
                    {
                        Title = labels[i],
                        Values = new ChartValues<double> { values[i] },
                        DataLabels = true,
                        LabelPoint = chartPoint =>
                            $"{valueFormatter(chartPoint.Y)} ({chartPoint.Participation:P1})"
                    });
                }

                AqiPieChart.Series = pieSeries;
            }
            else // 長條圖 / 折線圖
            {
                AqiChart.Visibility = Visibility.Visible;
                AqiPieChart.Visibility = Visibility.Collapsed;

                if (chartStyle == 0) // 長條圖
                {
                    AqiChart.Series.Add(new ColumnSeries
                    {
                        Title = ChartTitleText.Text,
                        Values = new ChartValues<double>(values),
                        DataLabels = true,
                        LabelPoint = point => valueFormatter(point.Y)
                    });
                }
                else // 折線圖
                {
                    AqiChart.Series.Add(new LineSeries
                    {
                        Title = ChartTitleText.Text,
                        Values = new ChartValues<double>(values),
                        DataLabels = true,
                        PointGeometrySize = 10,
                        LabelPoint = point => valueFormatter(point.Y)
                    });
                }

                AqiChart.AxisX.Add(new Axis
                {
                    Title = "分類",
                    Labels = labels,
                    LabelsRotation = 45
                });

                AqiChart.AxisY.Add(new Axis
                {
                    Title = isLengthMetric ? "長度 (公尺)" : "數量",
                    MinValue = 0,
                    LabelFormatter = valueFormatter
                });
            }
        }
    }

    public class UnderpassData
    {
        public string Number { get; set; }
        public string Name { get; set; }
        public string District { get; set; }
        public string Road { get; set; }
        public string Route { get; set; }
        public string Year { get; set; }
        public string Month { get; set; }
        public string Length { get; set; }
        public double LengthValue { get; set; }
        public string LengthDisplay { get; set; }
        public string MaxWidth { get; set; }
        public string MinWidth { get; set; }
        public string Object { get; set; }
        public string Structure { get; set; }
    }
}