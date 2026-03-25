using CbrCurrencies_NetCoreConsole.Models;
using CbrCurrencies_NetCoreConsole.Services.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace CbrCurrencies_NetCoreConsole.Services
{
    public class DatabaseImportService : IDatabaseImportService
    {
        private readonly string _connectionString;
        private readonly ILogger<DatabaseImportService> _logger;

        public DatabaseImportService(IConfiguration config, ILogger<DatabaseImportService> logger)
        {
            _connectionString = config.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("В файле настроек appsettings.json не найдена строка подключения");
            _logger = logger;
        }

        public async Task<DatabaseImportResult> ImportCurrencyRatesAsync(DateOnly date, List<CurrencyRateDto> currenciesRatesDtos)
        {
            using SqlConnection connection = new SqlConnection(_connectionString);
            await connection.OpenAsync();

            using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
            try
            {
                //Вместо записи данных во временную таблицу передадим данные в JSON массиве.
                //Новые версии SQL позволяют использовать JSON-массив как таблицу.
                //Учитывая, что данных немного, вариант вполне приемлемый.
                string json = JsonSerializer.Serialize(currenciesRatesDtos);


                // В одном запросе обновляем таблицы Currency и Rate с помощью MERGE.
                // По условию ТЗ, в справочник валют Currency только добавляем новые, старые НЕ обновляем.
                // В Rates новые добавляем, а старые обновляем.
                // Запрос возвращает результаты:
                // 1.Количество добавленных валют в справочник (записей в Currency)
                // 2.Количество обновленных и добавленных котировок (записей в Rates)
                // 3.Количество записей котировок за текущую дату всего (проверяем, что все записи из внешнего источника были внесены)
                string sql = @"
            SET NOCOUNT ON;

            MERGE INTO Currency as target
            USING (
                SELECT ID,NumCode,CharCode
                FROM OPENJSON(@json)
                WITH (ID varchar(50),NumCode varchar(50),CharCode varchar(50))
            ) as source
            ON (target.CharCode=source.CharCode)
            WHEN NOT MATCHED THEN
                INSERT (ID,NumCode,CharCode) VALUES (source.ID,source.NumCode,source.CharCode)
            OUTPUT $action as Action;

            MERGE INTO Rate as target
            USING (
                SELECT c.CurrencyId,@date as Date,j.RateValue as Value,j.Nominal
                FROM OPENJSON(@json)
                WITH (CharCode varchar(50),Date date,RateValue numeric(18,4),Nominal int) as j
                INNER JOIN Currency c ON j.CharCode=c.CharCode
            ) as source
            ON (target.Date=@date AND target.CurrencyId=source.CurrencyId)
            WHEN MATCHED AND (target.Value<>source.Value OR target.Nominal<>source.Nominal) THEN
                UPDATE SET target.Value=source.Value, target.Nominal=source.Nominal
            WHEN NOT MATCHED THEN
                INSERT (CurrencyId,Date,Value,Nominal) VALUES (source.CurrencyId,@date,source.Value,source.Nominal)
            OUTPUT $action as Action;

            SELECT COUNT(RateID) as ActualRatesCount FROM Rate WHERE Date=@date;
            ";

                using SqlCommand cmd = new SqlCommand(sql, connection, transaction);
                cmd.Parameters.AddWithValue("@json", json);
                cmd.Parameters.AddWithValue("@date", date);

                //Читаем результаты выполнения запроса
                
                
                
                using SqlDataReader reader = await cmd.ExecuteReaderAsync();

                //Количество добавленных валют
                int currencyInserts = 0;
                while (await reader.ReadAsync())
                {
                    currencyInserts++;
                }
                await reader.NextResultAsync();

                //Количество обновленных и добавленных котировок
                Dictionary<string, int> rateStats = new Dictionary<string, int>();                
                while (await reader.ReadAsync())
                {
                    string action = reader.GetString(0);
                    if (!rateStats.ContainsKey(action))
                        rateStats[action] = 0;
                    rateStats[action]++;
                }
                await reader.NextResultAsync();

                int rateInserts = rateStats.GetValueOrDefault("INSERT", 0);
                int rateUpdates = rateStats.GetValueOrDefault("UPDATE", 0);

                //Проверка количества котировок в базе и во внешнем источнике (xml-файле в данном случае) за указанную дату
                //Если совпадает, то все загрузилось корректно и полностью

                int ratesInDatabaseOnDateCount = 0;
                
                if (await reader.ReadAsync())
                    ratesInDatabaseOnDateCount = reader.GetInt32(0);

                await reader.CloseAsync();

                if (ratesInDatabaseOnDateCount != currenciesRatesDtos.Count)
                {
                    throw new InvalidOperationException(
                        $"Несоответствие количества котировок: ожидалось {currenciesRatesDtos.Count}, загружено {ratesInDatabaseOnDateCount}");
                }

                await transaction.CommitAsync();

                _logger.LogInformation(
                    "Валюты INSERT={CurrencyInserts}, котировки INSERT={RateInserts}, UPDATE={RateUpdates}",currencyInserts, rateInserts, rateUpdates);

                return new DatabaseImportResult
                {
                    Success = true,
                    RatesCount = ratesInDatabaseOnDateCount,
                    CurrencyInserts = currencyInserts,
                    RateInserts = rateInserts,
                    RateUpdates = rateUpdates
                };
            }
            catch (Exception ex)
            {
                await transaction.RollbackAsync();

                _logger.LogError(ex, "Ошибка импорта");

                return new DatabaseImportResult
                {
                    Success = false,
                    Error = ex.Message
                };
            }
        }

    }
}
