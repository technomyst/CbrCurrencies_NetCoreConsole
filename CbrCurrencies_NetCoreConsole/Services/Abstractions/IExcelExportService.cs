using CbrCurrencies_NetCoreConsole.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CbrCurrencies_NetCoreConsole.Services.Abstractions
{
    public interface IExcelExportService
    {
        string GenerateExcelWithCrossRates(List<CurrencyRateDto> currencyRateDtos, DateOnly date);
    }
}
