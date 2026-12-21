using NecroPanel.ApplicationN.Models;

namespace NecroPanel.ApplicationN.Interfaces;

public interface ISambaFileService
{
    Task<IReadOnlyList<ArquivoItemModel>> ListDirectoryAsync(string share, string relativePath);
    Task<string> ReadTextFileAsync(string share, string relativePath);
}
