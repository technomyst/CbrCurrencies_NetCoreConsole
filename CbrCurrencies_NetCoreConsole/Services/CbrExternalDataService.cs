using CbrCurrencies_NetCoreConsole.Models;
using CbrCurrencies_NetCoreConsole.Services.Abstractions;
using DocumentFormat.OpenXml.ExtendedProperties;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace CbrCurrencies_NetCoreConsole.Services
{
    public class CbrExternalDataService : IExternalDataService
    {
        private readonly string _apiUrlTemplate;
        private readonly ILogger<CbrExternalDataService> _logger;

        public CbrExternalDataService(IConfiguration configuration, ILogger<CbrExternalDataService> logger)
        {
            _apiUrlTemplate = configuration["ApiSettings:CurrenciesRatesOnDateUrl"]
                ??throw new InvalidOperationException("В appsettings.json не найден адрес API для получения валют. Параметр ApiSettings:CurrenciesRatesOnDateUrl."); 
            _logger = logger;
        }

        public async Task<List<CurrencyRateDto>> GetExternalDataAsync(DateOnly date)
        {
            //Отправляем запрос API
            using var httpClient = new HttpClient();

            string formattedDate = date.ToString("dd'/'MM'/'yyyy");
            string requestUrl = _apiUrlTemplate.Replace("{formattedDate}", formattedDate);
            _logger.LogInformation("Запрос курсов валют {apiUrlSource}", requestUrl);
            string response = await httpClient.GetStringAsync(requestUrl);

            //Парсим xml-ответ 
            XDocument doc = XDocument.Parse(response);

            var currencyRateDtos = doc.Descendants("Valute").Select(x=>new CurrencyRateDto
            {
                ID = x.Attribute("ID")?.Value ?? string.Empty,
                NumCode = x.Element("NumCode")?.Value ?? string.Empty,
                CharCode = x.Element("CharCode")?.Value ?? string.Empty,
                Nominal = int.TryParse(x.Element("Nominal")?.Value, out var n) ? n : -1,
                RateValue = decimal.TryParse(x.Element("Value")?.Value?.Replace(',', '.'),CultureInfo.InvariantCulture, out var val) ? val : -1m,
                Date = date
            }).ToList();

            var invalidData = currencyRateDtos
                .Where(x => x.RateValue < 0m
                    || x.Nominal <= 0
                    || string.IsNullOrEmpty(x.CharCode)
                    || string.IsNullOrEmpty(x.ID)
                    || string.IsNullOrEmpty(x.NumCode))
                .ToList();

            if (invalidData.Count > 0)
            {
                throw new InvalidOperationException($"Ошибка в данных выгрузки по валютам:{string.Join(',', invalidData.Select(x => x.CharCode))}");
            }

            return currencyRateDtos;
        }
    }
}
