namespace ToolManutencao.Services
{
    public record ResultadoLimpeza(int Arquivos, long Bytes, int Ignorados);

    /// <summary>Remove arquivos temporários antigos, preservando os que podem estar em uso.</summary>
    public class LimpezaService
    {
        private static readonly TimeSpan IdadeMinima = TimeSpan.FromHours(24);

        // Não segue links/junções, para nunca sair da pasta temporária
        private static readonly EnumerationOptions Opcoes = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        public static string[] PastasTemporarias() =>
            new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") }
                .Select(Path.TrimEndingDirectorySeparator)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(Directory.Exists)
                .ToArray();

        public ResultadoLimpeza Calcular(string pasta)
        {
            int arquivos = 0;
            long bytes = 0;
            foreach (var arquivo in ArquivosAntigos(pasta))
            {
                try { bytes += arquivo.Length; arquivos++; }
                catch (IOException) { }
            }
            return new ResultadoLimpeza(arquivos, bytes, 0);
        }

        public ResultadoLimpeza Limpar(string pasta)
        {
            int arquivos = 0, ignorados = 0;
            long bytes = 0;
            foreach (var arquivo in ArquivosAntigos(pasta).ToList())
            {
                try
                {
                    long tamanho = arquivo.Length;
                    arquivo.Delete();
                    bytes += tamanho;
                    arquivos++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ignorados++; }
            }

            // Das mais profundas para as mais rasas; Delete() sem recursão só remove pastas vazias
            var pastas = new DirectoryInfo(pasta).EnumerateDirectories("*", Opcoes)
                .Where(d => Antigo(d) && !EhDoDotnet(pasta, d.FullName))
                .OrderByDescending(d => d.FullName.Length)
                .ToList();
            foreach (var dir in pastas)
            {
                try { dir.Delete(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }

            return new ResultadoLimpeza(arquivos, bytes, ignorados);
        }

        private static IEnumerable<FileInfo> ArquivosAntigos(string pasta) =>
            new DirectoryInfo(pasta).EnumerateFiles("*", Opcoes)
                .Where(f => Antigo(f) && !EhDoDotnet(pasta, f.FullName));

        private static bool Antigo(FileSystemInfo item)
        {
            var maisRecente = item.CreationTimeUtc > item.LastWriteTimeUtc ? item.CreationTimeUtc : item.LastWriteTimeUtc;
            return DateTime.UtcNow - maisRecente > IdadeMinima;
        }

        // %TEMP%\.net guarda as bibliotecas extraídas do próprio executável de arquivo único
        private static bool EhDoDotnet(string pasta, string caminho) =>
            Path.GetRelativePath(pasta, caminho).Split(Path.DirectorySeparatorChar)[0].Equals(".net", StringComparison.OrdinalIgnoreCase);
    }
}
