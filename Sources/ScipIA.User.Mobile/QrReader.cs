// Reads a QR code in a picture of the camera.

using System;
using System.Collections.Generic;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace ScipIA.User.Mobile;

public static class QrReader
{

    public static string? GetText(byte[] Brightness,int Width,int Height)
    {

        try
        {

            // The camera places the brightness first, all a QR code needs
            BinaryBitmap Picture=new BinaryBitmap(new HybridBinarizer(new PlanarYUVLuminanceSource(Brightness,Width,Height,0,0,Width,Height,false)));

            return new QRCodeReader().decode(Picture,new Dictionary<DecodeHintType,object> { [DecodeHintType.TRY_HARDER]=true })?.Text;

        }
        catch(Exception)
        {

            // A blurred picture, the next one comes at once
            return null;

        }

    }
    // Returns the text of the code, or null.

}
