// What ScipIA expects from the compiler of any language.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ScipIA.Core.Workspace;

namespace ScipIA.Core.Compilers;

public interface ICompiler
{

    // Command shown to the user in the batch
    string CommandText { get; }

    // File holding the program entry point
    string EntryFile { get; }

    // Names of the libraries used to solve the unknown ones, null when the language has no such help
    NamespaceIndex? Names { get; }

    // Compiles the whole project folder
    Task<CompileResult> GetResultAsync(ProjectWorkspace Workspace,CancellationToken Cancellation);

}
