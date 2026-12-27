using System.Text;

namespace PipingIso.Core;

public static class TextEncodings
{
    static TextEncodings()
    {
#if !NETFRAMEWORK
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
#endif
    }

    /// کدپیج فایل DXF: Windows-1256 (فارسی/عربی). متن ASCII بدون تغییر است.
    public static Encoding Dxf => Encoding.GetEncoding(1256);
}
