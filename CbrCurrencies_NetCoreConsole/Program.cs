using CbrCurrencies_NetCoreConsole.Models;
using CbrCurrencies_NetCoreConsole.Services;
using CbrCurrencies_NetCoreConsole.Services.Abstractions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using System.Collections.Generic;
using System.Text;

namespace CbrCurrencies_NetCoreConsole
{
    internal class Program
    {
        static async Task<int> Main(string[] args)
        {
            //Для чтения XML в кодировке windows-1251
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            //Настройка Serilog
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.Console(outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
                .WriteTo.File(
                    path: "logs/app-.log",rollingInterval: RollingInterval.Day,retainedFileCountLimit: 7,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}",
                encoding: Encoding.UTF8)
                .CreateLogger();

            

            using var host = Host.CreateDefaultBuilder(args)
                .ConfigureAppConfiguration((context, config) =>
                {
                    config.Sources.Clear(); //Удаляем лишние Enviroment-переменные
                    config.AddJsonFile("appsettings.json", optional: false);
                })
                .ConfigureLogging((context, logging) =>
                {
                    logging.ClearProviders();
                    logging.AddSerilog();
                })
                .ConfigureServices((context, services) =>
                {
                    services.AddScoped<IExternalDataService, CbrExternalDataService>();
                    services.AddScoped<IDatabaseImportService, DatabaseImportService>();
                    services.AddScoped<IExcelExportService, ExcelExportService>();
                })
                .Build();

            var logger = host.Services.GetRequiredService<ILogger<Program>>();
            var dbImportService = host.Services.GetRequiredService<IDatabaseImportService>();
            var cbrService = host.Services.GetRequiredService<IExternalDataService>();
            var excelService = host.Services.GetRequiredService<IExcelExportService>();

            try
            {
                logger.LogInformation("=========Начало работы программы=========");
                //Валидация входного параметра
                if (args.Length > 1)
                {
                    logger.LogError("Слишком много параметров! Приложение принимает только один параметр - дату");
                    return 2;
                }

                DateOnly inputDate = DateOnly.FromDateTime(DateTime.Now);
                
                if (args.Length == 0)
                {
                    logger.LogWarning("Дата не указана. Будут оработаны данные котировок за текущую дату.");
                }

                if (args.Length == 1)
                {
                    //Дата указана некорректно
                    if (!DateOnly.TryParse(args[0], out inputDate))
                    {
                        logger.LogError("Неверный входной параметр. Должна быть указана дата. Выход из программы.");
                        return 2;
                    }

                    logger.LogInformation("Введена дата {inputDate}", inputDate.ToString("dd'/'MM'/'yyyy"));
                }

                // Загрузка с сайта ЦБ в формате xml
                logger.LogInformation("Загрузка курсов валют из внешнего источника...");

                var currencyRateDtos = await cbrService.GetExternalDataAsync(inputDate);

                logger.LogInformation("Получено записей (валют с котировками) из внешнего источника: {currencyRateCount}",
                    currencyRateDtos.Count);

                // Запись в БД
                logger.LogInformation("Импорт данных  в БД...");
                DatabaseImportResult importResult = await dbImportService.ImportCurrencyRatesAsync(inputDate, currencyRateDtos);
                if (!importResult.Success)
                {
                    logger.LogError("Ошибка импорта:{Error}", importResult.Error);
                    return 1;
                }

                logger.LogInformation("Импорт данных успешно завершен. Обработано записей с котировками {RatesCount}", importResult.RatesCount);

                //Формируем Excel-файл с кросс-курсами

                // По условию ТЗ, файл Excel формируется "После загрузки котировок в БД".
                // Поскольку у нас уже есть в памяти все необходимые данные для формирования Excel,
                // и в ТЗ не сказано, что данные после загрузки требуется считать из БД,
                // то сформируем файл из того, что уже есть в памяти (currencyRateDtos).
                // Однако, из условия следует, что если загрузка в БД не прошла, то и файл Excel не следует формировать (эта проверка выполнена выше).

                string excelFilename=excelService.GenerateExcelWithCrossRates(currencyRateDtos, inputDate);
                logger.LogInformation("Экспорт кросс-курсов валют в файл Excel {excelFilename} завершен", excelFilename);

                return 0;
            }
            catch (Exception ex)
            {
                logger.LogCritical(ex, "Критическая ошибка");
                return 1;
            }
        }
    }
}
