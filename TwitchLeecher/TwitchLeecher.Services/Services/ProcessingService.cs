using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using TwitchLeecher.Core.Models;
using TwitchLeecher.Services.Interfaces;
using TwitchLeecher.Shared.Helpers;
using TwitchLeecher.Shared.IO;

namespace TwitchLeecher.Services.Services
{
    internal class ProcessingService : IProcessingService
    {
        private const string PLAYLIST_FILE = "chunks.m3u8";

        #region Constants

        public string FFMPEGExe =>
            RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                ? "ffmpeg"
                : Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "ffmpeg.exe");

        #endregion Constants

        #region Properties

        #endregion Properties

        #region Methods

        public IEnumerable<string> ConcatParts(Action<string> log, Action<string> setStatus, Action<double> setProgress,
            TwitchPlaylist vodPlaylist, string concatFile, CancellationToken cancellationToken)
        {
            var warnings = new List<string>();
            
            setStatus("Merging files");
            setProgress(0);

            log(Environment.NewLine + Environment.NewLine + "Merging all VOD parts into '" + concatFile + "'...");

            using (FileStream outputStream = new FileStream(concatFile, FileMode.OpenOrCreate, FileAccess.Write))
            {
                TwitchPlaylistPart initSegment = vodPlaylist.InitSegment;

                if (initSegment != null)
                {
                    if (File.Exists(initSegment.LocalFile))
                    {
                        using (FileStream initStream = new FileStream(initSegment.LocalFile, FileMode.Open, FileAccess.Read))
                        {
                            initStream.CopyTo(outputStream);
                        }

                        FileSystem.DeleteFile(initSegment.LocalFile);
                    }
                    else
                    {
                        warnings.Add($"Warning: missing VOD init segment: {initSegment.LocalFile}");
                    }
                }

                int partsCount = vodPlaylist.Count;

                for (int i = 0; i < partsCount; i++)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        outputStream.Close();
                        FileSystem.DeleteFile(concatFile);
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    TwitchPlaylistPart part = vodPlaylist[i];

                    if (!File.Exists(part.LocalFile)) {
                        warnings.Add($"Warning: missing VOD segment: {part.LocalFile}");
                        continue;
                    }

                    using (FileStream partStream = new FileStream(part.LocalFile, FileMode.Open, FileAccess.Read))
                    {
                        partStream.CopyTo(outputStream);
                    }

                    FileSystem.DeleteFile(part.LocalFile);

                    setProgress(i * 100 / partsCount);
                }
            }

            setProgress(100);
            return warnings;
        }


        public void ConvertVideo(Action<string> log, Action<string> setStatus, Action<double> setProgress,
            Action<bool> setIsIndeterminate, string sourceFile, string outputFile, CropInfo cropInfo, CancellationToken cancellationToken, string codecs = null)
        {
            RunFfmpeg(log, setStatus, setProgress, setIsIndeterminate, sourceFile, outputFile, cropInfo, null, cancellationToken, codecs);
        }

        public IEnumerable<string> ConvertParts(Action<string> log, Action<string> setStatus,
            Action<double> setProgress, Action<bool> setIsIndeterminate, TwitchPlaylist vodPlaylist,
            string outputFile, CropInfo cropInfo, CancellationToken cancellationToken, string codecs = null)
        {
            // Streams init segment + chunks (the exact bytes ConcatParts would write) into ffmpeg's stdin, so no
            // merged intermediate file is needed. stdin is not seekable, so for CropStart ffmpeg reads the chunks
            // through a playlist instead.
            var warnings = new List<string>();

            if (cropInfo.CropStart)
            {
                string playlistFile = WriteLocalPlaylist(vodPlaylist, warnings);
                RunFfmpeg(log, setStatus, setProgress, setIsIndeterminate, playlistFile, Path.GetFullPath(outputFile), cropInfo,
                    null, cancellationToken, codecs);
                return warnings;
            }

            RunFfmpeg(log, setStatus, setProgress, setIsIndeterminate, null, outputFile, cropInfo, stdin =>
            {
                TwitchPlaylistPart initSegment = vodPlaylist.InitSegment;

                if (initSegment != null)
                {
                    if (File.Exists(initSegment.LocalFile))
                    {
                        if (!PipeFile(initSegment.LocalFile, stdin))
                        {
                            return;
                        }
                    }
                    else
                    {
                        warnings.Add($"Warning: missing VOD init segment: {initSegment.LocalFile}");
                    }
                }

                int partsCount = vodPlaylist.Count;

                for (int i = 0; i < partsCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    TwitchPlaylistPart part = vodPlaylist[i];

                    if (!File.Exists(part.LocalFile))
                    {
                        warnings.Add($"Warning: missing VOD segment: {part.LocalFile}");
                        continue;
                    }

                    if (!PipeFile(part.LocalFile, stdin))
                    {
                        // ffmpeg stopped reading (e.g. reached the -t limit); remaining chunks are not needed
                        return;
                    }
                }
            }, cancellationToken, codecs);

            return warnings;
        }

        // Seeking in the merged .ts lost the picture up to the next keyframe (up to 2 s of sound only); through a playlist
        // ffmpeg starts at the keyframe before the cut. Only for .ts chunks: with MP4 ones it is the other way round.
        private static string WriteLocalPlaylist(TwitchPlaylist vodPlaylist, List<string> warnings)
        {
            if (vodPlaylist.InitSegment != null)
            {
                throw new InvalidOperationException("MP4 chunks must be merged before they are cropped.");
            }

            StringBuilder sb = new StringBuilder("#EXTM3U\n#EXT-X-VERSION:3\n#EXT-X-TARGETDURATION:" +
                (int)Math.Ceiling(vodPlaylist.Max(p => p.Length)) + "\n#EXT-X-PLAYLIST-TYPE:VOD\n");

            foreach (TwitchPlaylistPart part in vodPlaylist)
            {
                if (!File.Exists(part.LocalFile))
                {
                    warnings.Add($"Warning: missing VOD segment: {part.LocalFile}");
                    continue;
                }

                sb.Append("#EXTINF:").Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(",\n")
                    .Append(Path.GetFileName(part.LocalFile)).Append('\n');
            }

            string playlistFile = Path.Combine(Path.GetDirectoryName(vodPlaylist[0].LocalFile), PLAYLIST_FILE);
            File.WriteAllText(playlistFile, sb.Append("#EXT-X-ENDLIST\n").ToString());
            return playlistFile;
        }

        // Copies a chunk into ffmpeg's stdin and deletes it. Returns false if ffmpeg closed its input early.
        private static bool PipeFile(string file, Stream stdin)
        {
            using (FileStream fs = new FileStream(file, FileMode.Open, FileAccess.Read))
            {
                byte[] buffer = new byte[81920];
                int read;

                while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    try
                    {
                        stdin.Write(buffer, 0, read);
                    }
                    catch (IOException)
                    {
                        return false;
                    }
                }
            }

            FileSystem.DeleteFile(file);
            return true;
        }

        // ffmpeg 7.1 moves a seek back by 0.125 s when the video has B-frames. That close to the first chunk's start it then
        // misses the first keyframe, and the picture comes in 2 s late. Starting up to 0.13 s early can't be noticed.
        internal static bool NeedsSeek(CropInfo cropInfo) => cropInfo.CropStart && cropInfo.Start >= 0.13;

        // ffmpeg marks H.265 in an MP4 as "hev1", which macOS shows no thumbnail for; "hvc1" it does. Takes Twitch's codecs.
        // Not for other codecs: ffmpeg stops with an error.
        internal static string[] VideoTagArgs(string codec) =>
            codec != null && new[] { "hvc1", "hev1" }.Any(codec.Contains)
                ? new[] { "-tag:v", "hvc1" }
                : Array.Empty<string>();

        private void RunFfmpeg(Action<string> log, Action<string> setStatus, Action<double> setProgress,
            Action<bool> setIsIndeterminate, string sourceFile, string outputFile, CropInfo cropInfo,
            Action<Stream> feedStdin, CancellationToken cancellationToken = default, string codecs = null)
        {
            bool piped = feedStdin != null;

            setStatus("Converting Video");
            setIsIndeterminate(true);

            log(Environment.NewLine + Environment.NewLine + "Executing '" + FFMPEGExe + "' on '" +
                (piped ? "VOD parts (streamed)" : sourceFile) + "'...");

            ProcessStartInfo psi = new ProcessStartInfo(FFMPEGExe)
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                RedirectStandardInput = true,
                StandardErrorEncoding = Encoding.UTF8,
                StandardOutputEncoding = Encoding.UTF8,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            if (!piped && Path.GetFileName(sourceFile) == PLAYLIST_FILE)
            {
                // run in the chunk folder: ffmpeg reads a full playlist path as a URL, and a "#" or "?" in it breaks that
                psi.WorkingDirectory = Path.GetDirectoryName(sourceFile);
                sourceFile = PLAYLIST_FILE;
            }

            // ffmpeg reads stdin for interactive commands; inherited garbage there corrupted conversions (#92)
            psi.ArgumentList.Add("-nostdin");
            psi.ArgumentList.Add("-y");

            if (NeedsSeek(cropInfo))
            {
                psi.ArgumentList.Add("-ss");
                psi.ArgumentList.Add(cropInfo.Start.ToString(CultureInfo.InvariantCulture));
            }

            psi.ArgumentList.Add("-i");
            psi.ArgumentList.Add(piped ? "pipe:0" : sourceFile);
            psi.ArgumentList.Add("-c:v");
            psi.ArgumentList.Add("copy");

            foreach (string arg in VideoTagArgs(codecs))
            {
                psi.ArgumentList.Add(arg);
            }

            psi.ArgumentList.Add("-c:a");
            psi.ArgumentList.Add("copy");

            if (cropInfo.CropEnd)
            {
                psi.ArgumentList.Add("-t");
                psi.ArgumentList.Add(cropInfo.Length.ToString(CultureInfo.InvariantCulture));
            }

            psi.ArgumentList.Add(outputFile);

            log(Environment.NewLine + "Command line arguments: " + string.Join(" ", psi.ArgumentList) + Environment.NewLine);

            using (Process p = new Process())
            {
                FixedSizeQueue<string> logQueue = new FixedSizeQueue<string>(200);

                TimeSpan duration = TimeSpan.FromSeconds(cropInfo.Length);

                DataReceivedEventHandler outputDataReceived = new DataReceivedEventHandler((s, e) =>
                {
                    try
                    {
                        if (!string.IsNullOrWhiteSpace(e.Data))
                        {
                            string dataTrimmed = e.Data.Trim();

                            logQueue.Enqueue(dataTrimmed);

                            if (dataTrimmed.StartsWith("frame", StringComparison.OrdinalIgnoreCase) &&
                                duration != TimeSpan.Zero)
                            {
                                string timeStr = dataTrimmed.Substring(dataTrimmed.IndexOf("time") + 4).Trim();
                                timeStr = timeStr.Substring(timeStr.IndexOf("=") + 1).Trim();
                                timeStr = timeStr.Substring(0, timeStr.IndexOf(" ")).Trim();

                                if (TimeSpan.TryParse(timeStr, out TimeSpan current))
                                {
                                    setIsIndeterminate(false);
                                    setProgress(current.TotalMilliseconds / duration.TotalMilliseconds * 100);
                                }
                                else
                                {
                                    setIsIndeterminate(true);
                                }
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        log(Environment.NewLine + "An error occured while reading '" + FFMPEGExe + "' output stream!" +
                            Environment.NewLine + Environment.NewLine + ex.ToString());
                    }
                });

                p.OutputDataReceived += outputDataReceived;
                p.ErrorDataReceived += outputDataReceived;
                p.StartInfo = psi;
                p.Start();
                p.BeginErrorReadLine();
                p.BeginOutputReadLine();

                // a cancel stops ffmpeg straight away; the exit code below then reports it
                using CancellationTokenRegistration killOnCancel = cancellationToken.Register(() =>
                {
                    try { p.Kill(true); } catch { }
                });

                if (piped)
                {
                    try
                    {
                        feedStdin(p.StandardInput.BaseStream);
                        p.StandardInput.BaseStream.Close();
                    }
                    catch
                    {
                        // canceled or failed while feeding: stop ffmpeg and drop the partial output
                        try { if (!p.HasExited) p.Kill(true); } catch { }
                        p.WaitForExit();
                        try { if (File.Exists(outputFile)) File.Delete(outputFile); } catch { }
                        cancellationToken.ThrowIfCancellationRequested();
                        throw;
                    }
                }

                p.WaitForExit();

                if (p.ExitCode == 0)
                {
                    log(Environment.NewLine + "Video conversion complete!");
                }
                else
                {
                    // a half-written video looks finished and blocks the retry with "File already exists"
                    try { if (File.Exists(outputFile)) File.Delete(outputFile); } catch { }
                    cancellationToken.ThrowIfCancellationRequested();

                    if (!logQueue.IsEmpty)
                    {
                        foreach (string line in logQueue)
                        {
                            log(Environment.NewLine + line);
                        }
                    }

                    throw new ApplicationException("An error occured while converting the video!");
                }
            }
        }

        #endregion Methods
    }
}