# Image compressor

## Publish and run

Publish the project in Visual Studio using its folder profile, or run from the project directory:

```powershell
dotnet publish -c Release
```

Copy the complete published folder to a 64-bit Windows machine, then run `SiloSync.ImageCompressor.exe`. The publish is self-contained: the target machine does not need .NET or Python installed. Enter the source directory and JPEG quality when prompted; press Enter for quality 85. The app asks for `YES` before changing any files.

**The default mode permanently replaces the original JPEGs with lossy compressed versions.** Make a backup and test a small sample first. JPEG re-encoding loses detail even at quality 100; running it repeatedly can further degrade quality.

To provide arguments instead of entering the directory and quality at the prompts:

```powershell
SiloSync.ImageCompressor.exe "C:\Images" 85
```

The app searches recursively for `.jpg` and `.jpeg` files and keeps their names. Other files and reparse points are skipped; read-only files are reported as errors. Each JPEG is encoded into a temporary file in its own directory, checked, and replaced only if the result is smaller. The volume must have enough free space for one temporary image at a time. If an error occurs the app logs it and continues; the summary excludes failed files and the exit code is nonzero. Avoid modifying the images while the app runs.

The optional quality is 1–100 and defaults to 85. A lower quality may save more space but further reduce quality. Reducing 8 GB to below 6 GB needs more than 25% savings and is not guaranteed.

The separate-copy mode remains available using `SiloSync.ImageCompressor.exe --lossy-copy "C:\Images" "E:\ImageCopies" 85`. The source and output must be separate, non-nested directories, without directory links in their paths; existing output files are never overwritten. The original lossless in-place mode is available as `SiloSync.ImageCompressor.exe --lossless "C:\Images"`.
