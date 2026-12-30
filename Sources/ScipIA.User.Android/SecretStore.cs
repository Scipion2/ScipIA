// Saves the key of the computer, encrypted by a key that never leaves the secure chip of the phone.

using System;
using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace ScipIA.User.Android;

public class SecretStore
{

    private const string STORE="AndroidKeyStore";
    private const string KEY_NAME="ScipIA.Computer";
    private const string MODE="AES/GCM/NoPadding";
    private const int NONCE_SIZE=12;
    private const int TAG_BITS=128;

    private readonly ISharedPreferences Values;

    public SecretStore(Context Owner)
    {

        Values=Owner.GetSharedPreferences("computer",FileCreationMode.Private)!;

    }
    // Opens the private values of the application.

    private static IKey GetKey()
    {

        KeyStore Store=KeyStore.GetInstance(STORE)!;
        Store.Load(null);
        IKey? Key=Store.GetKey(KEY_NAME,null);

        if(Key is not null)
            return Key;

        KeyGenerator Maker=KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes,STORE)!;
        Maker.Init(new KeyGenParameterSpec.Builder(KEY_NAME,KeyStorePurpose.Encrypt|KeyStorePurpose.Decrypt)
            .SetBlockModes(KeyProperties.BlockModeGcm)!
            .SetEncryptionPaddings(KeyProperties.EncryptionPaddingNone)!
            .SetKeySize(256)!
            .Build());

        return Maker.GenerateKey()!;

    }
    // Returns the key of the secure chip, created the first time.

    public void SetSecret(byte[]? Text)
    {

        ISharedPreferencesEditor Editor=Values.Edit()!;

        if(Text is null)
            Editor.Remove("secret");
        else
        {

            Cipher Machine=Cipher.GetInstance(MODE)!;
            Machine.Init(CipherMode.EncryptMode,GetKey());
            byte[] Nonce=Machine.GetIV()!;
            byte[] Hidden=Machine.DoFinal(Text)!;
            byte[] Whole=new byte[Nonce.Length+Hidden.Length];
            Nonce.CopyTo(Whole,0);
            Hidden.CopyTo(Whole,Nonce.Length);
            Editor.PutString("secret",Convert.ToBase64String(Whole));

        }

        Editor.Commit();

    }
    // Encrypts and saves, or deletes with null.

    public byte[]? GetSecret()
    {

        string? Saved=Values.GetString("secret",null);

        if(Saved is null)
            return null;

        try
        {

            byte[] Whole=Convert.FromBase64String(Saved);
            Cipher Machine=Cipher.GetInstance(MODE)!;
            Machine.Init(CipherMode.DecryptMode,GetKey(),new GCMParameterSpec(TAG_BITS,Whole,0,NONCE_SIZE));

            return Machine.DoFinal(Whole,NONCE_SIZE,Whole.Length-NONCE_SIZE);

        }
        catch(GeneralSecurityException)
        {

            // Android can lose its keys after a change of lock: a new pairing is then needed
            return null;

        }

    }
    // Reads and decrypts.

}
