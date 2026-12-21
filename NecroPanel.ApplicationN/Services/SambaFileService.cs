using System.Text;
using NecroPanel.ApplicationN.Interfaces;
using NecroPanel.ApplicationN.Models;
using SMBLibrary;
using SMBLibrary.Client;

namespace NecroPanel.ApplicationN.Services;

public sealed class SambaFileService : ISambaFileService
{
    private const int MaximumTextFileBytes = 2 * 1024 * 1024;

    public async Task<IReadOnlyList<ArquivoItemModel>> ListDirectoryAsync(string share, string relativePath)
    {
        var credentials = await GetCredentialsAsync();
        return await Task.Run(() => WithShare(credentials, share, store =>
        {
            string path = NormalizePath(relativePath);
            NTStatus status = store.CreateFile(
                out object directoryHandle,
                out _,
                path,
                AccessMask.GENERIC_READ,
                SMBLibrary.FileAttributes.Directory,
                ShareAccess.Read | ShareAccess.Write,
                CreateDisposition.FILE_OPEN,
                CreateOptions.FILE_DIRECTORY_FILE,
                null);

            EnsureSuccess(status, "Não foi possível abrir a pasta Samba.");
            try
            {
                status = store.QueryDirectory(
                    out List<QueryDirectoryFileInformation> entries,
                    directoryHandle,
                    "*",
                    FileInformationClass.FileDirectoryInformation);

                if (status != NTStatus.STATUS_SUCCESS && status != NTStatus.STATUS_NO_MORE_FILES)
                    EnsureSuccess(status, "Não foi possível listar a pasta Samba.");

                return (IReadOnlyList<ArquivoItemModel>)entries
                    .OfType<FileDirectoryInformation>()
                    .Select(entry =>
                    {
                        string name = entry.FileName.ToString();
                        bool isDirectory = (entry.FileAttributes & SMBLibrary.FileAttributes.Directory) != 0;
                        return new ArquivoItemModel
                        {
                            Nome = name,
                            Caminho = JoinPath(path, name),
                            IsDiretorio = isDirectory
                        };
                    })
                    .Where(item => item.Nome is not "." and not "..")
                    .OrderByDescending(item => item.IsDiretorio)
                    .ThenBy(item => item.Nome, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
            finally
            {
                store.CloseFile(directoryHandle);
            }
        }));
    }

    public async Task<string> ReadTextFileAsync(string share, string relativePath)
    {
        var credentials = await GetCredentialsAsync();
        return await Task.Run(() => WithShare(credentials, share, store =>
        {
            string path = NormalizePath(relativePath);
            NTStatus status = store.CreateFile(
                out object fileHandle,
                out _,
                path,
                AccessMask.GENERIC_READ,
                SMBLibrary.FileAttributes.Normal,
                ShareAccess.Read | ShareAccess.Write,
                CreateDisposition.FILE_OPEN,
                CreateOptions.FILE_NON_DIRECTORY_FILE,
                null);

            EnsureSuccess(status, "Não foi possível abrir o arquivo Samba.");
            try
            {
                using var content = new MemoryStream();
                long offset = 0;
                while (true)
                {
                    status = store.ReadFile(out byte[] data, fileHandle, offset, 64 * 1024);
                    if (status == NTStatus.STATUS_END_OF_FILE)
                        break;

                    EnsureSuccess(status, "Falha ao ler o arquivo Samba.");
                    if (data.Length == 0)
                        break;
                    offset += data.Length;
                    if (offset > MaximumTextFileBytes)
                        throw new InvalidOperationException("O arquivo é maior que o limite de leitura de 2 MB.");

                    content.Write(data, 0, data.Length);
                }

                return Encoding.UTF8.GetString(content.ToArray()).TrimStart('\uFEFF');
            }
            finally
            {
                store.CloseFile(fileHandle);
            }
        }));
    }

    private static T WithShare<T>(Credentials credentials, string share, Func<ISMBFileStore, T> action)
    {
        var client = new SMB2Client();
        ISMBFileStore? store = null;
        try
        {
            if (!client.Connect(credentials.Host, SMBTransportType.DirectTCPTransport))
                throw new IOException("Não foi possível conectar ao servidor Samba na porta 445.");

            EnsureSuccess(client.Login(string.Empty, credentials.User, credentials.Password), "Falha na autenticação Samba.");
            store = client.TreeConnect(share, out NTStatus status);
            EnsureSuccess(status, $"Não foi possível acessar o compartilhamento '{share}'.");
            return action(store);
        }
        finally
        {
            try { store?.Disconnect(); } catch { }
            try { if (client.IsConnected) client.Disconnect(); } catch { }
        }
    }

    private static async Task<Credentials> GetCredentialsAsync()
    {
        string host = Preferences.Get("SAMBA_HOST", "").Trim();
        if (string.IsNullOrWhiteSpace(host))
            host = Preferences.Get("SSH_HOST", "").Trim();
        string user = Preferences.Get("SAMBA_USER", "").Trim();
        string? password = await SecureStorage.GetAsync("SAMBA_PASSWORD");

        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user) || string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Configure host, usuário e senha Samba na tela de configurações.");

        return new Credentials(host, user, password);
    }

    private static string NormalizePath(string path)
    {
        string[] segments = (path ?? string.Empty)
            .Replace('/', '\\')
            .Split('\\', StringSplitOptions.RemoveEmptyEntries);

        if (segments.Any(segment => segment is "." or ".."))
            throw new ArgumentException("Caminho Samba inválido.", nameof(path));

        return string.Join("\\", segments);
    }

    private static string JoinPath(string parent, string name) =>
        string.IsNullOrEmpty(parent) ? name : $"{parent}\\{name}";

    private static void EnsureSuccess(NTStatus status, string message)
    {
        if (status != NTStatus.STATUS_SUCCESS)
            throw new IOException($"{message} ({status}).");
    }

    private sealed record Credentials(string Host, string User, string Password);
}
