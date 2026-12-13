using SistemKontrolMerkezi.Services;

namespace SistemKontrolMerkezi.Models;

/// <summary>
/// Windows Update Agent (WUA) COM API taramasından dönen tek bir eksik Windows güncellemesini taşır.
/// </summary>
public sealed record WindowsUpdateItem(
    string UpdateId,
    string Title,
    string KbArticle,
    long MaxDownloadSizeBytes,
    bool IsDownloaded)
{
    public string FormattedSize
    {
        get
        {
            if (MaxDownloadSizeBytes <= 0)
            {
                return L.T("Bilinmiyor", "Unknown");
            }

            if (MaxDownloadSizeBytes >= 1024L * 1024L * 1024L)
            {
                return $"{MaxDownloadSizeBytes / (1024d * 1024d * 1024d):0.00} GB";
            }

            if (MaxDownloadSizeBytes >= 1024L * 1024L)
            {
                return $"{MaxDownloadSizeBytes / (1024d * 1024d):0.0} MB";
            }

            return $"{Math.Max(1, MaxDownloadSizeBytes / 1024d):0} KB";
        }
    }
}
