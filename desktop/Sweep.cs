// AdeeboMeter on the Linux desktop - both programs unpack a few libraries into ~/.net/<program>/<build> when they first start. Each new version would
// leave the last one's behind (28 MB): the folders of older builds are taken away again.
using System;
using System.IO;

namespace AdeeboMeter
{
    static class Sweep
    {
        public static void Old()
        {
            try
            {
                foreach (var d in ((AppContext.GetData("NATIVE_DLL_SEARCH_DIRECTORIES") as string) ?? "").Split(':'))
                {
                    if (d == "") continue; var me = new DirectoryInfo(d.TrimEnd('/')); var app = me.Parent; if (app == null || app.Parent == null || app.Parent.Name != ".net" || !app.Name.StartsWith("adeebometer", StringComparison.Ordinal)) continue;
                    foreach (var o in app.GetDirectories()) if (o.Name != me.Name && o.LinkTarget == null && (DateTime.UtcNow - o.LastWriteTimeUtc).TotalHours > 1) o.Delete(true);
                }
            }
            catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }
}
