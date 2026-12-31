using System.Management;

namespace ToolManutencao.Services
{
    public static class Wmi
    {
        public static List<ManagementObject> Consultar(string consulta, string escopo = @"root\cimv2")
        {
            var opcoes = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(30) };
            using var searcher = new ManagementObjectSearcher(new ManagementScope(escopo), new ObjectQuery(consulta), opcoes);
            return searcher.Get().Cast<ManagementObject>().ToList();
        }
    }
}
