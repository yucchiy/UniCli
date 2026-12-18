# Third Party Notices

The assemblies in this folder are modified copies of the netstandard2.0 builds from the NuGet
packages below. Each assembly and its references are renamed with a `UniCli.` prefix and the
strong-name key is removed, so they never collide with another copy loaded in the Unity Editor.
Namespaces and code are unchanged. `tools/bundle-roslyn.sh` in the UniCli repository reproduces
them.

| Component | NuGet package | License |
| --- | --- | --- |
| Roslyn (Microsoft.CodeAnalysis) | Microsoft.CodeAnalysis.Common 3.11.0 | MIT |
| Roslyn (Microsoft.CodeAnalysis.CSharp) | Microsoft.CodeAnalysis.CSharp 3.11.0 | MIT |
| System.Collections.Immutable | System.Collections.Immutable 5.0.0 | MIT |
| System.Reflection.Metadata | System.Reflection.Metadata 5.0.0 | MIT |
| System.Runtime.CompilerServices.Unsafe | System.Runtime.CompilerServices.Unsafe 5.0.0 | MIT |

## MIT License

Copyright (c) .NET Foundation and Contributors

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and
associated documentation files (the "Software"), to deal in the Software without restriction,
including without limitation the rights to use, copy, modify, merge, publish, distribute,
sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or
substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT
NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND
NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM,
DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT
OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
