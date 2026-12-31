using System.Text.RegularExpressions;

namespace ToolManutencao.Services
{
    /// <summary>Conta eventos do log "Sistema" do Windows.</summary>
    public class EventosService
    {
        public const int Dias = 30;
        public const int Maximo = 100;

        private readonly ProcessRunner _runner;

        public EventosService(ProcessRunner runner) => _runner = runner;

        /// <param name="filtro">Condição XPath sobre o System do evento, ex.: "Level=2" ou "EventID=41".</param>
        public int Contar(string provedor, string filtro)
        {
            long milissegundos = (long)TimeSpan.FromDays(Dias).TotalMilliseconds;
            string consulta = $"*[System[Provider[@Name='{provedor}'] and ({filtro}) and TimeCreated[timediff(@SystemTime) <= {milissegundos}]]]";
            var resultado = _runner.Executar("wevtutil.exe", ["qe", "System", $"/q:{consulta}", "/f:xml", $"/c:{Maximo}"]);
            if (!resultado.Sucesso) throw new InvalidOperationException($"não foi possível ler os eventos ({resultado.Motivo})");
            return Regex.Matches(resultado.Saida, "<Event ").Count;
        }

        public static string Formatar(int total) => total >= Maximo ? $"{Maximo} ou mais" : total.ToString();
    }
}
