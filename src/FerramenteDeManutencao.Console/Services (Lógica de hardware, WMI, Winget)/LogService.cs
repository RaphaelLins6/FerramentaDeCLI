using System.Text;

namespace ToolManutencao.Services
{
    /// <summary>Grava um arquivo de log por dia.</summary>
    public class LogService
    {
        private readonly string _pasta;

        public LogService(string? pasta = null)
        {
            // No Windows usa ProgramData, para o log ser o mesmo qualquer que seja o usuário administrador
            var baseLog = OperatingSystem.IsWindows()
                ? Environment.SpecialFolder.CommonApplicationData
                : Environment.SpecialFolder.LocalApplicationData;
            _pasta = pasta ?? Path.Combine(Environment.GetFolderPath(baseLog), "FerramentaDeManutencao", "Logs");
        }

        public string CaminhoArquivo => Path.Combine(_pasta, $"{DateTime.Now:yyyy-MM-dd}.log");

        public void Registrar(string mensagem)
        {
            try
            {
                Directory.CreateDirectory(_pasta);
                File.AppendAllText(CaminhoArquivo, $"[{DateTime.Now:HH:mm:ss}] {mensagem}{Environment.NewLine}", Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Falha ao gravar o log não pode interromper a manutenção
            }
        }
    }
}
