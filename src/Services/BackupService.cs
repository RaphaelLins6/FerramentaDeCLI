using Microsoft.Win32;
using ToolManutencao.Models;

namespace ToolManutencao.Services
{
    /// <summary>Copia arquivos do usuário, drivers e redes Wi-Fi. Nunca apaga nada na origem nem no destino.</summary>
    public class BackupService
    {
        private const int ReinicioNecessario = 3010;

        // Nome no registro do Windows -> pasta no backup e local padrão dentro do perfil
        private static readonly (string Chave, string Nome, string Padrao)[] PastasConhecidas =
        [
            ("Desktop", "Área de Trabalho", "Desktop"),
            ("Personal", "Documentos", "Documents"),
            ("My Pictures", "Imagens", "Pictures"),
            ("My Video", "Vídeos", "Videos"),
            ("My Music", "Músicas", "Music"),
            ("{374DE290-123F-4565-9164-39C4925E467B}", "Downloads", "Downloads"),
            ("Favorites", "Favoritos", "Favorites")
        ];

        private readonly ProcessRunner _runner;

        public BackupService(ProcessRunner runner) => _runner = runner;

        public static string NomeDaPasta(string conteudo) => $"Backup_{conteudo}_{Environment.MachineName}_{DateTime.Now:yyyy-MM-dd_HHmmss}";

        // --- ARQUIVOS DO USUÁRIO ---

        public static List<PerfilUsuario> LerPerfis() =>
            Wmi.Consultar("SELECT LocalPath, SID, Loaded FROM Win32_UserProfile WHERE Special=FALSE")
                .Select(o => (Caminho: o["LocalPath"]?.ToString() ?? "", Sid: o["SID"]?.ToString() ?? "", Carregado: o["Loaded"] is true))
                // Contas locais ou de domínio (S-1-5-21) e do Entra ID (S-1-12-1); o resto são contas de serviço
                .Where(p => (p.Sid.StartsWith("S-1-5-21-") || p.Sid.StartsWith("S-1-12-1-")) && Directory.Exists(p.Caminho))
                .Select(p => new PerfilUsuario(Path.GetFileName(p.Caminho), p.Caminho, p.Sid, p.Carregado))
                .OrderBy(p => p.Nome)
                .ToList();

        /// <summary>Lê o local real das pastas, que muda quando o OneDrive ou o usuário as redireciona.</summary>
        public static List<PastaUsuario> LerPastas(PerfilUsuario perfil)
        {
            using var chave = Registry.Users.OpenSubKey($@"{perfil.Sid}\Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders");
            return PastasConhecidas
                .Select(p =>
                {
                    // Sem expandir: %USERPROFILE% apontaria para quem está executando a ferramenta
                    var valor = chave?.GetValue(p.Chave, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    string caminho = valor?.Replace("%USERPROFILE%", perfil.Caminho, StringComparison.OrdinalIgnoreCase)
                        ?? Path.Combine(perfil.Caminho, p.Padrao);
                    return new PastaUsuario(p.Nome, Path.TrimEndingDirectorySeparator(caminho));
                })
                .Where(p => Directory.Exists(p.Caminho))
                .DistinctBy(p => p.Caminho.ToLowerInvariant())
                .ToList();
        }

        public static long CalcularTamanho(string pasta)
        {
            long total = 0;
            var pendentes = new Stack<DirectoryInfo>([new DirectoryInfo(pasta)]);
            while (pendentes.TryPop(out var atual))
            {
                try
                {
                    foreach (var item in atual.EnumerateFileSystemInfos())
                    {
                        if (item is FileInfo arquivo) total += arquivo.Length;
                        // Junções e links apontam para outro lugar e o robocopy também os ignora
                        else if (item is DirectoryInfo dir && dir.LinkTarget == null) pendentes.Push(dir);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return total;
        }

        /// <returns>Nulo se o destino serve; caso contrário, o motivo.</returns>
        public static string? ValidarDestino(string destino, IEnumerable<string> origens, long bytesNecessarios)
        {
            if (!Path.IsPathFullyQualified(destino)) return "informe o caminho completo, como E:\\Backup";
            string completo = Path.GetFullPath(destino);
            string raiz = Path.GetPathRoot(completo)!;
            if (!Directory.Exists(raiz)) return $"a unidade {raiz} não está acessível";
            foreach (var origem in origens)
            {
                if (EstaDentro(completo, origem)) return $"o destino está dentro de {origem}, que será copiada";
            }

            // Pastas de rede não informam o espaço livre por aqui
            if (raiz.StartsWith(@"\\")) return null;
            long livre = new DriveInfo(raiz).AvailableFreeSpace;
            const double gb = 1024.0 * 1024 * 1024;
            return livre < bytesNecessarios * 1.05
                ? $"falta espaço: são {bytesNecessarios / gb:N1} GB e há {livre / gb:N1} GB livres em {raiz}"
                : null;
        }

        public static bool EstaDentro(string caminho, string pasta)
        {
            string relativo = Path.GetRelativePath(pasta, caminho);
            return relativo == "." || (!Path.IsPathRooted(relativo) && relativo != ".." && !relativo.StartsWith(@"..\"));
        }

        public ResultadoProcesso CopiarPasta(PastaUsuario pasta, string destino) =>
            // Códigos do robocopy abaixo de 8 significam cópia sem falhas
            _runner.Executar("robocopy.exe",
                [pasta.Caminho, Path.Combine(destino, pasta.Nome), "/E", "/COPY:DAT", "/DCOPY:T", "/R:1", "/W:1", "/XJ", "/MT:8", "/NFL", "/NDL", "/NP", "/NJH"],
                TimeSpan.FromHours(12), aceitar: codigo => codigo < 8);

        // --- DRIVERS ---

        public ResultadoProcesso ExportarDrivers(string destino)
        {
            Directory.CreateDirectory(destino);
            return _runner.Executar("pnputil.exe", ["/export-driver", "*", destino], TimeSpan.FromHours(1));
        }

        public ResultadoProcesso RestaurarDrivers(string origem) =>
            _runner.Executar("pnputil.exe", ["/add-driver", Path.Combine(origem, "*.inf"), "/subdirs", "/install"], TimeSpan.FromHours(1),
                // 259: todos os drivers já estavam instalados
                aceitar: codigo => codigo is ReinicioNecessario or 259);

        // --- WI-FI ---

        /// <summary>Exporta os perfis com a senha em texto puro, que é o que permite restaurá-los em outra instalação.</summary>
        public (ResultadoProcesso Resultado, int Redes) ExportarWifi(string destino)
        {
            Directory.CreateDirectory(destino);
            var resultado = _runner.Executar("netsh.exe", ["wlan", "export", "profile", "key=clear", $"folder={destino}"]);
            return (resultado, Directory.EnumerateFiles(destino, "*.xml").Count());
        }

        public List<(string Rede, ResultadoProcesso Resultado)> RestaurarWifi(string origem) =>
            Directory.EnumerateFiles(origem, "*.xml")
                .Select(arquivo => (Path.GetFileNameWithoutExtension(arquivo),
                    _runner.Executar("netsh.exe", ["wlan", "add", "profile", $"filename={arquivo}", "user=all"])))
                .ToList();
    }
}
