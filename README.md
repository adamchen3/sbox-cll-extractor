# S&box CLL Extractor

### Overview

S&box CLL Extractor is a simple utility for extracting the .cs and .razor files from the CLL files distributed on sbox.game.

### Installation
1. Go to the most recent release you see on GitHub.
2. Download the .zip file attached to that release.
3. Extract the contents of the .zip file to an empty directory.

### Usage
1. Run SboxCllExtractor.exe
2. When prompted, enter the path to a CLL file and press the enter key.
3. An output directory should appear in the same directory as the .exe file you extracted.
4. The extracted .cs and .razor files should appear in the folder for the compiler name recorded in the CLL archive (usually the package's org.ident).

The extractor reads the CLL code archive format used by s&box: a GZip-compressed `GMCA` archive containing the compiler settings, references, C# syntax trees, additional files (including Razor files), and source path mappings.

If multiple archived files map to the same project path, the extractor preserves each file using its distinct archive path instead of overwriting it. In this case, the archive does not retain enough information to reconstruct the original separate source roots exactly.
