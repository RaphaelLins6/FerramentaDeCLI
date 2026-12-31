using System.Text;
using System.Text.RegularExpressions;

namespace ToolManutencao.Services
{
    /// <summary>Reparo do Windows, plano de energia e licença.</summary>
    public class ManutencaoService
    {
        // Concluído, mas exige reiniciar
        public const int ReinicioNecessario = 3010;

        private static readonly TimeSpan LimiteReparo = TimeSpan.FromHours(3);

        private readonly ProcessRunner _runner;

        public ManutencaoService(ProcessRunner runner) => _runner = runner;

        public ResultadoProcesso ExecutarDism() =>
            _runner.Executar("dism.exe", ["/online", "/cleanup-image", "/restorehealth"], LimiteReparo, aceitar: c => c == ReinicioNecessario);

        // O SFC escreve em UTF-16 quando a saída é redirecionada
        public ResultadoProcesso ExecutarSfc() =>
            _runner.Executar("sfc.exe", ["/scannow"], LimiteReparo, Encoding.Unicode);

        public ResultadoProcesso ConsultarLicenca() =>
            _runner.Executar("cscript.exe", ["//nologo", Path.Combine(Environment.SystemDirectory, "slmgr.vbs"), "/xpr"]);

        public ResultadoProcesso AtivarDesempenhoMaximo()
        {
            const string guidModelo = "e9a42b02-d5df-448d-aa00-03f14749eb61";
            const string padraoGuid = @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}";

            // Reaproveita o plano se ele já existir, para não criar uma cópia a cada execução
            var lista = _runner.Executar("powercfg.exe", ["/list"]);
            var existente = Regex.Match(lista.Saida, $@"({padraoGuid})\s+\((?:Desempenho M.ximo|Ultimate Performance)\)", RegexOptions.IgnoreCase);
            string guid = existente.Groups[1].Value;

            if (!existente.Success)
            {
                // A cópia recebe um GUID novo, e é ele que precisa ser ativado
                var copia = _runner.Executar("powercfg.exe", ["-duplicatescheme", guidModelo]);
                if (!copia.Sucesso) return copia;
                guid = Regex.Match(copia.Saida, padraoGuid).Value;
                if (guid.Length == 0) return copia with { Falha = "o Windows não informou o plano criado" };
            }

            return _runner.Executar("powercfg.exe", ["/setactive", guid]);
        }
    }
}
