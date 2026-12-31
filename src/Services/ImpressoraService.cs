using Microsoft.Win32;

namespace ToolManutencao.Services
{
    public record Impressora(string Nome, bool Padrao, bool Offline, int Documentos);

    public class ImpressoraService
    {
        private readonly ProcessRunner _runner;

        public ImpressoraService(ProcessRunner runner) => _runner = runner;

        public List<Impressora> Listar()
        {
            // O nome do trabalho vem como "Impressora, número"
            var trabalhos = Wmi.Consultar("SELECT Name FROM Win32_PrintJob")
                .Select(o => o["Name"]?.ToString() ?? "")
                .Select(n => n.LastIndexOf(", ", StringComparison.Ordinal) is int i and >= 0 ? n[..i] : n)
                .ToList();
            return Wmi.Consultar("SELECT Name, Default, WorkOffline FROM Win32_Printer")
                .Select(o => (Nome: o["Name"]?.ToString() ?? "", Padrao: o["Default"] is true, Offline: o["WorkOffline"] is true))
                .Select(p => new Impressora(p.Nome, p.Padrao, p.Offline, trabalhos.Count(t => t == p.Nome)))
                .OrderByDescending(p => p.Padrao).ThenBy(p => p.Nome)
                .ToList();
        }

        public ResultadoProcesso ReiniciarSpooler()
        {
            var parada = Parar();
            return parada.Sucesso ? Iniciar() : parada;
        }

        /// <summary>Apaga os documentos presos. O serviço volta a ser iniciado mesmo que algo falhe.</summary>
        public (ResultadoProcesso Resultado, int Apagados, int Presos) LimparFila()
        {
            int apagados = 0, presos = 0;
            var resultado = Parar();
            if (!resultado.Sucesso) return (resultado, 0, 0);
            try
            {
                // Cada documento usa um arquivo .spl (conteúdo) e um .shd (configuração)
                foreach (var arquivo in Directory.EnumerateFiles(PastaDaFila()).Where(EhDaFila).ToList())
                {
                    try { File.Delete(arquivo); apagados++; }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { presos++; }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                resultado = resultado with { Falha = ex.Message };
            }
            finally
            {
                var inicio = Iniciar();
                if (!inicio.Sucesso) resultado = inicio;
            }
            _runner.Registrar($"FILA DE IMPRESSÃO: {apagados} arquivo(s) apagado(s), {presos} em uso");
            return (resultado, apagados, presos);
        }

        public static bool EhDaFila(string caminho) =>
            Path.GetExtension(caminho).ToLowerInvariant() is ".spl" or ".shd";

        private static string PastaDaFila()
        {
            using var chave = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Print\Printers");
            return chave?.GetValue("DefaultSpoolDirectory") as string ?? Path.Combine(Environment.SystemDirectory, "spool", "PRINTERS");
        }

        private static bool EstaParado() =>
            Wmi.Consultar("SELECT State FROM Win32_Service WHERE Name='Spooler'").Any(o => o["State"]?.ToString() == "Stopped");

        private ResultadoProcesso Parar() =>
            EstaParado() ? new ResultadoProcesso(0, "", "") : _runner.Executar("net.exe", ["stop", "spooler", "/y"]);

        private ResultadoProcesso Iniciar() => _runner.Executar("net.exe", ["start", "spooler"]);
    }
}
