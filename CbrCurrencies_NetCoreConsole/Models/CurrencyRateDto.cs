using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace CbrCurrencies_NetCoreConsole.Models
{
    public class CurrencyRateDto
    {
        public string ID { get; set; } = string.Empty;
        public string NumCode { get; set; } = string.Empty;
        public string CharCode { get; set; } = string.Empty;
        public decimal RateValue { get; set; }
        public int Nominal { get; set; }
        public DateOnly Date { get; set; }

    }
}
