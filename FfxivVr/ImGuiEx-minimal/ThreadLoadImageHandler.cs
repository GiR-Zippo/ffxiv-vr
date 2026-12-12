using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using FfxivVR;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;

namespace ECommons.ImGuiMethods;
#nullable disable

internal class ImageLoadingResult
{
    internal ISharedImmediateTexture ImmediateTexture;
    internal IDalamudTextureWrap TextureWrap;
    internal IDalamudTextureWrap Texture => ImmediateTexture?.GetWrapOrDefault() ?? TextureWrap;
    internal bool IsCompleted = false;

    public ImageLoadingResult(ISharedImmediateTexture immediateTexture)
    {
        ImmediateTexture = immediateTexture;
    }

    public ImageLoadingResult(IDalamudTextureWrap textureWrap)
    {
        TextureWrap = textureWrap;
    }

    public ImageLoadingResult()
    {
    }
}


public class ThreadLoadImageHandler
{
    internal static ConcurrentDictionary<string, ImageLoadingResult> CachedTextures = [];
    internal static ConcurrentDictionary<(uint ID, bool HQ), ImageLoadingResult> CachedIcons = [];

    private static readonly List<Func<byte[], byte[]>> _conversionsToBitmap = [b => b,];
    private static volatile bool ThreadRunning = false;
    internal static HttpClient httpClient = null;

    /// <summary>
    /// Override error action if you wish. Will be executed on non-game main thread.
    /// </summary>
    public static Action<Exception, string> ErrorAction = null;

    /// <inheritdoc cref="TryGetIconTextureWrap(uint, bool, out IDalamudTextureWrap)" />
    public static bool TryGetIconTextureWrap(int icon, bool hq, out IDalamudTextureWrap textureWrap) => TryGetIconTextureWrap((uint)icon, hq, out textureWrap);

    /// <summary>
    /// Attempts to load game icon. <b>Do NOT cache <paramref name="textureWrap"/></b> and call this function every time before you want to work with it.
    /// </summary>
    /// <param name="icon"></param>
    /// <param name="hq"></param>
    /// <param name="textureWrap"></param>
    /// <returns></returns>
    public static bool TryGetIconTextureWrap(uint icon, bool hq, out IDalamudTextureWrap textureWrap)
    {
        ImageLoadingResult result;
        if (!CachedIcons.TryGetValue((icon, hq), out result))
        {
            result = new();
            CachedIcons[(icon, hq)] = result;
            BeginThreadIfNotRunning();
        }
        textureWrap = result.Texture;
        return result.Texture != null;
    }

    /// <summary>
    /// Attempts to load image from URL, game path or file on disk. <b>Do NOT cache <paramref name="textureWrap"/></b> and call this function every time before you want to work with it.
    /// </summary>
    /// <param name="url">URL, game path or file on disk</param>
    /// <param name="textureWrap"></param>
    /// <returns></returns>
    public static bool TryGetTextureWrap(string url, out IDalamudTextureWrap textureWrap)
    {
        ImageLoadingResult result;
        if (!CachedTextures.TryGetValue(url, out result))
        {
            result = new();
            CachedTextures[url] = result;
            Plugin.EarlyLogger.Debug($"[ThreadLoadImageHandler] Requesting {url} for the first time");
            BeginThreadIfNotRunning();
        }
        textureWrap = result.Texture;
        return result.Texture != null;
    }

    internal static void BeginThreadIfNotRunning()
    {
        httpClient ??= new()
        {
            Timeout = TimeSpan.FromSeconds(10),
        };
        if (ThreadRunning) return;
        Plugin.EarlyLogger.Verbose("Starting ThreadLoadImageHandler");
        ThreadRunning = true;
        new Thread(() =>
        {
            var idleTicks = 0;
            try
            {
                while (idleTicks < 100)
                {
                    try
                    {
                        {
                            if (CachedTextures.TryGetFirst(x => x.Value.IsCompleted == false, out var keyValuePair))
                            {
                                idleTicks = 0;
                                keyValuePair.Value.IsCompleted = true;
                                Plugin.EarlyLogger.Verbose("Loading image " + keyValuePair.Key);
                                if (keyValuePair.Key.StartsWith("http:", StringComparison.OrdinalIgnoreCase) || keyValuePair.Key.StartsWith("https:", StringComparison.OrdinalIgnoreCase))
                                {
                                    var result = httpClient.GetAsync(keyValuePair.Key).Result;
                                    result.EnsureSuccessStatusCode();
                                    var content = result.Content.ReadAsByteArrayAsync().Result;

                                    IDalamudTextureWrap texture = null;
                                    List<Exception> exceptions = [];
                                    foreach (var conversion in _conversionsToBitmap)
                                    {
                                        if (conversion == null) continue;

                                        try
                                        {
                                            texture = Plugin.Texture.CreateFromImageAsync(conversion(content)).Result;
                                            if (texture != null) goto Success;
                                        }
                                        catch (Exception ex)
                                        {
                                            exceptions.Add(ex);
                                        }
                                    }
                                    if (ErrorAction != null)
                                    {
                                        ErrorAction(null, $"While loading {keyValuePair.Key} an exception occurred:");
                                        exceptions.Each(x => ErrorAction(x, null));
                                    }
                                    else
                                    {
                                        Plugin.EarlyLogger.Error($"While loading {keyValuePair.Key} an exception occurred:");
                                    }
                                Success:
                                    keyValuePair.Value.TextureWrap = texture;
                                }
                                else
                                {
                                    if (File.Exists(keyValuePair.Key))
                                    {
                                        keyValuePair.Value.ImmediateTexture = Plugin.Texture.GetFromFile(keyValuePair.Key);
                                    }
                                    else
                                    {
                                        keyValuePair.Value.ImmediateTexture = Plugin.Texture.GetFromGame(keyValuePair.Key);
                                    }
                                }
                            }
                        }
                        {
                            if (CachedIcons.TryGetFirst(x => x.Value.IsCompleted == false, out var keyValuePair))
                            {
                                idleTicks = 0;
                                keyValuePair.Value.IsCompleted = true;
                                Plugin.EarlyLogger.Verbose($"Loading icon {keyValuePair.Key.ID}, hq={keyValuePair.Key.HQ}");
                                keyValuePair.Value.ImmediateTexture = Plugin.Texture.GetFromGameIcon(new(keyValuePair.Key.ID, hiRes: keyValuePair.Key.HQ));
                            }
                        }
                    }
                    catch (Exception e)
                    {
                        if (ErrorAction != null)
                        {
                            ErrorAction(e, $"An error occurred while loading icon");
                        }
                    }
                    idleTicks++;
                    if (!CachedTextures.Any(x => x.Value.IsCompleted) && !CachedIcons.Any(x => x.Value.IsCompleted)) Thread.Sleep(100);
                }
            }
            catch (Exception e)
            {
                if (ErrorAction != null)
                {
                    ErrorAction(e, $"An error occurred while running ThreadLoadImageHandler");
                }
            }
            Plugin.EarlyLogger.Verbose($"Stopping ThreadLoadImageHandler, ticks={idleTicks}");
            ThreadRunning = false;
        }).Start();
    }

    public static void AddConversionToBitmap(Func<byte[], byte[]> conversion)
    {
        _conversionsToBitmap.Add(conversion);
    }

    public static void RemoveConversionToBitmap(Func<byte[], byte[]> conversion)
    {
        _conversionsToBitmap.Remove(conversion);
    }
}