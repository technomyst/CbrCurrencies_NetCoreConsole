using CbrCurrencies_NetCoreConsole.Models;
using CbrCurrencies_NetCoreConsole.Services.Abstractions;
using ClosedXML.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CbrCurrencies_NetCoreConsole.Services
{
    public class ExcelExportService : IExcelExportService
    {
        private readonly string _excelFilePath;
        private readonly string _sortCurrenciesMethod;
        private readonly ILogger<ExcelExportService> _logger;
        public ExcelExportService(IConfiguration configuration,ILogger<ExcelExportService> logger)
        {
            //Путь экспорта файла Excel. По умолчанию в папку с программой (и по ТЗ)
            _excelFilePath = configuration["ExcelExportSettings:ExportFilePath"] ?? string.Empty;
            //Способ сортировки валют в Excel. По умолчанию сортировка по алфавиту
            _sortCurrenciesMethod = configuration["ExcelExportSettings:SortCurrenciesOnSheets"] ??"Alphabet";
            _logger = logger;
        }
        

        private List<string> SortCurrencyCharCodes(Dictionary<string,decimal> currencyRates)
        {
            //Сортировка в соответствии с настройками в appsetting.json

            if (_sortCurrenciesMethod.StartsWith("PopularCurrenciesFirst:"))
            {
                //Получаем список приоритетных в сортировке валют из appsetting.json
                List<string> popularCurrencyCharCodes = _sortCurrenciesMethod
                                             .Replace("PopularCurrenciesFirst:",string.Empty)                                             
                                             .Split(',',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries) 
                                             .Select(c=>c.Trim())
                                             .ToList();

                
                if (popularCurrencyCharCodes.Count == 0)
                {
                    _logger.LogWarning("Сортировка Excel: В настройке SortCurrenciesOnSheets валюты не найдены. Будет произведена сортировка по алфавиту.");
                    return currencyRates.Keys.OrderBy(c => c).ToList();
                }


                //Валюты в настройке appsettings.json, которые не были найдены в выгрузке
                var notFoundedCharcodes = popularCurrencyCharCodes.Where(c=>!currencyRates.ContainsKey(c)) .ToList();

                if (notFoundedCharcodes.Count > 0)
                {
                    _logger.LogWarning(
                        "Сортировка Excel: Не все валюты из настройки SortCurrenciesOnSheets были найдены в текущей выгрузке. Они будут проигнорированы: {CharCodes}",
                        string.Join(", ", notFoundedCharcodes)
                    );
                }

                // Оставляем те валюты из настройки appsettings.json, которые есть в выгрузке.
                // Сохраняем порядок, который указан в appsettings.json.
                var foundPopularCharCodes = popularCurrencyCharCodes.Where(c=>currencyRates.ContainsKey(c)).ToList();

                //Остальные валюты вслед за популярными идут по алфавиту
                var othersCharCodes = currencyRates.Keys.Where(c=>!foundPopularCharCodes.Contains(c)).OrderBy(c=>c).ToList();

                // Получаем итоговый список для сортировки
                return foundPopularCharCodes.Concat(othersCharCodes).ToList();
            }
            
            //По умолчанию сортировка по алфавиту "Alphabet"
            return currencyRates.Keys.OrderBy(c => c).ToList();
        }
        
        //Возвращает имя сформированного Excel-файла 
        public string GenerateExcelWithCrossRates(List<CurrencyRateDto> currencyRateDtos, DateOnly date)
        {
            
            // Получаем курс для одной единицы валюты
            // Проверка Nominal (исключить деление на 0) была сделана еще на этапе чтения из внешнего источника
            
            var ratesByCurrency = currencyRateDtos.ToDictionary(cr=>cr.CharCode, cr=>cr.RateValue/cr.Nominal);

            //В списке xml с сайта ЦБ нет RUB, а по ТЗ лист в Excel с ним должен быть ("Например, на первом листе курсы всех валют в рублях")
            //Поэтому добавим вручную
            
            ratesByCurrency.Add("RUB", 1m);

            // Если Excel-файл прежназначен для чтения человеком (а не для дальнейшей загрузки в какую-либо систему),
            // то можно отсортировать и листы, и валюты.
            // В ТЗ этот момент не указан.
            // Метод сортировки указан в appsettings.json

            List<string> sortedCurrencyCharCodes = SortCurrencyCharCodes(ratesByCurrency);
            
            //Создаем Excel-файл

            using var workbook = new XLWorkbook();

            //Проходимся по отсортированному списку Charcode валют

            foreach (string baseCurrency in sortedCurrencyCharCodes)
            {
                //Называем лист кодом валюты
                string sheetName = baseCurrency;
                var worksheet = workbook.Worksheets.Add(sheetName);

                //Первая строка - с заголовками столбцов
                worksheet.Cell(1, 1).Value = "Валюта";
                worksheet.Cell(1, 2).Value = $"Курс к {baseCurrency} ";
                worksheet.Row(1).Style.Font.Bold = true;

                int row = 2;

                // Списки валют на листах также должны быть отстортированы
                foreach (string targetCurrency in sortedCurrencyCharCodes)
                {
                    //Для самой валюты не считаем (получится 1)  и не выводим в Excel
                    if (targetCurrency == baseCurrency)
                        continue;
                    //Считаем кросс-курс                                        
                    worksheet.Cell(row, 1).Value = targetCurrency;
                    worksheet.Cell(row, 2).Value = ratesByCurrency[targetCurrency] / ratesByCurrency[baseCurrency];
                    worksheet.Cell(row, 2).Style.NumberFormat.Format = "0.000000";

                    row++;
                }

                worksheet.Columns().AdjustToContents();
            }
            
            string fileName = $"{date:yyyyMMdd}.xlsx";
            string fullPath = Path.Combine(_excelFilePath, fileName);
            if (File.Exists(fullPath)) File.Delete(fullPath);

            workbook.SaveAs(fullPath);

            return fileName;
        }
    }
}
