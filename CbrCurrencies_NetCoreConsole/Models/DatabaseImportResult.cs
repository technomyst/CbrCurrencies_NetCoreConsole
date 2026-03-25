using ClosedXML.Excel;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CbrCurrencies_NetCoreConsole.Models
{
    public class DatabaseImportResult
    {
        public bool Success { get; set; }
        public int RatesCount { get; set; } 
        public int CurrencyInserts { get; set; }
        public int RateInserts { get; set; }
        public int RateUpdates { get; set; }
        public string? Error { get; set; }

    }


     
}
