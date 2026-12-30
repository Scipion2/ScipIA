// Full screen camera that looks for the QR code shown by the computer. No picture is kept.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.Hardware;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using ScipIA.User.Mobile;
using Camera=Android.Hardware.Camera;

namespace ScipIA.User.Android;

[Activity(Label="Scanner le QR code",Exported=false,ScreenOrientation=ScreenOrientation.Portrait,Theme="@style/ScipiaTheme")]
public class ScanActivity : Activity,ISurfaceHolderCallback,Camera.IPreviewCallback
{

    private const int CAMERA_REQUEST=1;

    // Sharp enough for a QR code, small enough to stay quick
    private const int WANTED_WIDTH=1280;

    private static TaskCompletionSource<string?>? Answer;

    // True until the camera has given its answer
    public static bool IsOpen=>Answer is not null&&!Answer.Task.IsCompleted;

    private SurfaceView? Screen;
    private Camera? Lens;
    private Camera.Size? PictureSize;
    private bool IsScreenReady;
    private int IsReading;

    public static Task<string?> GetScannedAsync(Activity Owner)
    {

        Answer?.TrySetResult(null);
        Answer=new TaskCompletionSource<string?>();
        Owner.StartActivity(new Intent(Owner,typeof(ScanActivity)));

        return Answer.Task;

    }
    // Opens the camera and waits for a code.

    protected override void OnCreate(Bundle? State)
    {

        base.OnCreate(State);
        FrameLayout Whole=new FrameLayout(this);
        Whole.SetBackgroundColor(Color.Black);
        Screen=new SurfaceView(this);
        Screen.Holder!.AddCallback(this);
        Whole.AddView(Screen,new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,ViewGroup.LayoutParams.WrapContent,GravityFlags.Center));

        TextView Help=new TextView(this) { Text="Vise le QR code affiché sur le PC",TextSize=18,Gravity=GravityFlags.Center };
        Help.SetTextColor(Color.White);
        Help.SetBackgroundColor(new Color(13,19,38,200));
        Help.SetPadding(40,60,40,220);
        Whole.AddView(Help,new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent,ViewGroup.LayoutParams.WrapContent,GravityFlags.Bottom));
        SetContentView(Whole);

        if(CheckSelfPermission(Manifest.Permission.Camera)!=Permission.Granted)
            RequestPermissions([Manifest.Permission.Camera],CAMERA_REQUEST);

    }
    // Builds the screen and asks for the camera.

    public override void OnRequestPermissionsResult(int Request,string[] Names,[GeneratedEnum] Permission[] Results)
    {

        base.OnRequestPermissionsResult(Request,Names,Results);

        if(Results.Length>0&&Results[0]==Permission.Granted)
            SetCameraStarted();
        else
            SetFinished(null,"Sans l'appareil photo, saisis le code à la main.");

    }
    // Starts after the agreement of the user.

    protected override void OnResume()
    {

        base.OnResume();
        SetCameraStarted();

    }
    // Starts again after a break.

    protected override void OnPause()
    {

        SetCameraStopped();
        base.OnPause();

    }
    // Gives the camera back to the other applications.

    protected override void OnDestroy()
    {

        if(IsFinishing)
            Answer?.TrySetResult(null);

        base.OnDestroy();

    }
    // Answers nothing when the user goes back.

    //[Section Camera]

    private void SetCameraStarted()
    {

        if(Lens is not null||!IsScreenReady||CheckSelfPermission(Manifest.Permission.Camera)!=Permission.Granted)
            return;

        try
        {

            int Number=GetBackCamera(out int Angle);
            Lens=Camera.Open(Number)??throw new InvalidOperationException();
            Camera.Parameters Settings=Lens.GetParameters()!;
            PictureSize=GetBestSize(Settings.SupportedPreviewSizes!);
            Settings.SetPreviewSize(PictureSize.Width,PictureSize.Height);
            Settings.PreviewFormat=ImageFormatType.Nv21;

            if(Settings.SupportedFocusModes!.Contains(Camera.Parameters.FocusModeContinuousPicture))
                Settings.FocusMode=Camera.Parameters.FocusModeContinuousPicture;

            Lens.SetParameters(Settings);
            Lens.SetDisplayOrientation(Angle);

            // The camera is lying in the phone, so its width becomes the height
            FrameLayout.LayoutParams Place=(FrameLayout.LayoutParams)Screen!.LayoutParameters!;
            Place.Height=Resources!.DisplayMetrics!.WidthPixels*PictureSize.Width/PictureSize.Height;
            Screen.LayoutParameters=Place;

            Lens.SetPreviewDisplay(Screen.Holder);
            Lens.SetPreviewCallback(this);
            Lens.StartPreview();

        }
        catch(Exception Error) when(Error is Java.Lang.Exception or InvalidOperationException)
        {

            SetFinished(null,"Appareil photo indisponible. Saisis le code à la main.");

        }

    }
    // Opens the back camera and shows it.

    private static int GetBackCamera(out int Angle)
    {

        Camera.CameraInfo Description=new Camera.CameraInfo();

        for(int Index=0;Index<Camera.NumberOfCameras;Index++)
        {

            Camera.GetCameraInfo(Index,Description);

            if(Description.Facing==CameraFacing.Back)
            {

                Angle=Description.Orientation;
                return Index;

            }

        }

        throw new InvalidOperationException();

    }
    // Finds the back camera and the way it is mounted.

    private static Camera.Size GetBestSize(IList<Camera.Size> Sizes)
    {

        Camera.Size Best=Sizes[0];

        for(int Index=1;Index<Sizes.Count;Index++)
        {

            if(Math.Abs(Sizes[Index].Width-WANTED_WIDTH)<Math.Abs(Best.Width-WANTED_WIDTH))
                Best=Sizes[Index];

        }

        return Best;

    }
    // Chooses the size closest to the wanted one.

    private void SetCameraStopped()
    {

        Camera? Old=Lens;
        Lens=null;
        Old?.SetPreviewCallback(null);
        Old?.StopPreview();
        Old?.Release();

    }
    // Closes the camera.

    public void SurfaceCreated(ISurfaceHolder Holder)
    {

        IsScreenReady=true;
        SetCameraStarted();

    }
    // The screen can now receive the picture.

    public void SurfaceChanged(ISurfaceHolder Holder,[GeneratedEnum] Format Format,int Width,int Height)
    {
    }
    // The preview adapts by itself.

    public void SurfaceDestroyed(ISurfaceHolder Holder)
    {

        IsScreenReady=false;
        SetCameraStopped();

    }
    // The screen disappears.

    //[Section Reading]

    public void OnPreviewFrame(byte[]? Data,Camera? Source)
    {

        // One picture at a time, the others are dropped
        if(Data is null||PictureSize is null||Interlocked.Exchange(ref IsReading,1)==1)
            return;

        int Width=PictureSize.Width;
        int Height=PictureSize.Height;

        Task.Run(()=>
        {

            string? Text=QrReader.GetText(Data,Width,Height);

            if(Text is not null)
                RunOnUiThread(()=>SetFinished(Text,null));

            Interlocked.Exchange(ref IsReading,0);

        });

    }
    // Looks for a code in the picture, away from the screen thread.

    private void SetFinished(string? Text,string? Problem)
    {

        if(Problem is not null)
            Answer?.TrySetException(new InvalidOperationException(Problem));

        Answer?.TrySetResult(Text);
        SetCameraStopped();
        Finish();

    }
    // Gives the result and closes the camera.

}
