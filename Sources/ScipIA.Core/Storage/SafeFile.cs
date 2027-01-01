// Writes files on Windows even when another program opens them for a moment.

using System;
using System.IO;
using System.Threading;

namespace ScipIA.Core.Storage;

public static class SafeFile
{

    private const int MAX_ATTEMPTS=12;
    private const int FIRST_WAIT=20;

    public static void SetDone(string FilePath,Action Work)
    {

        for(int Attempt=1;;Attempt++)
        {

            try
            {

                Work();
                return;

            }
            catch(Exception Error) when(Error is UnauthorizedAccessException or IOException&&Error is not DirectoryNotFoundException and not FileNotFoundException)
            {

                if(Attempt>=MAX_ATTEMPTS)
                    throw new IOException("Windows refuse d'écrire "+FilePath+". Un autre programme l'utilise sans doute : antivirus, éditeur ou synchronisation. ("+Error.Message+")",Error);

                // An antivirus or an indexer keeps a new file open for a few tens of milliseconds
                Thread.Sleep(FIRST_WAIT*Attempt);

            }

        }

    }
    // Does a short work on a file, and tries again for about 1.5 second when Windows refuses it.

}
