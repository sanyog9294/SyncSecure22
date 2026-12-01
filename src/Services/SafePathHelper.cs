using System;
using System.Collections.Generic;
using System.IO;
using System.Security;

namespace SyncSecure22.Services
{
    /// <summary>
    /// Security utility providing strict path canonicalization and sanitization to prevent
    /// Directory Traversal / Zip-Slip / Drive-Relative CWD / NTFS ADS vulnerabilities across local and remote operations.
    /// </summary>
    public static class SafePathHelper
    {
        private static readonly HashSet<string> WindowsReservedNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "CON", "PRN", "AUX", "NUL", "CLOCK$",
            "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
            "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9"
        };

        /// <summary>
        /// Combines a base directory with an untrusted relative path or file name.
        /// Guarantees that the resulting canonical path cannot escape baseDir via '..', drive-relative paths, or ':'.
        /// </summary>
        public static string SafePathCombine(string baseDir, string untrustedSubPath)
        {
            if (string.IsNullOrEmpty(baseDir))
                throw new ArgumentNullException(nameof(baseDir));

            string fullBase = Path.GetFullPath(baseDir);
            string baseRoot = Path.GetPathRoot(fullBase);
            if (!string.Equals(fullBase, baseRoot, StringComparison.OrdinalIgnoreCase))
            {
                fullBase = fullBase.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }

            if (string.IsNullOrWhiteSpace(untrustedSubPath))
                return fullBase;

            if (untrustedSubPath.Contains(':', StringComparison.Ordinal) || Path.IsPathFullyQualified(untrustedSubPath))
            {
                throw new SecurityException(
                    $"[Path Traversal Blocked] Qualified path or alternate data stream specifier forbidden: '{untrustedSubPath}'."
                );
            }

            // 1. Strip leading directory separators cleanly so Path.Combine treats it as relative
            string sanitized = untrustedSubPath.TrimStart('\\', '/');
            if (string.IsNullOrEmpty(sanitized))
                return fullBase;

            // 2. Canonicalize combined path without losing drive-root backslash (e.g. D:\)
            string fullCombined = Path.GetFullPath(Path.Combine(fullBase, sanitized));

            // 3. Verify strict directory boundary containment
            string prefix = fullBase.EndsWith(Path.DirectorySeparatorChar)
                ? fullBase
                : fullBase + Path.DirectorySeparatorChar;
            bool isContained = fullCombined.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                               string.Equals(fullCombined, fullBase, StringComparison.OrdinalIgnoreCase);

            if (!isContained)
            {
                throw new SecurityException(
                    $"[Path Traversal Blocked] Untrusted path '{untrustedSubPath}' attempts to traverse outside target directory '{baseDir}'."
                );
            }

            return fullCombined;
        }

        /// <summary>
        /// Sanitizes a single relative path segment (file or folder name) against invalid Windows characters,
        /// colons (NTFS ADS), trailing dots/spaces, and reserved DOS device names.
        /// </summary>
        public static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "unnamed_item";

            string baseName = Path.GetFileName(name.Replace('\\', '/'));
            if (string.IsNullOrWhiteSpace(baseName) || baseName == "." || baseName == "..")
            {
                return "sanitized_item";
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            foreach (char c in invalidChars)
            {
                baseName = baseName.Replace(c, '_');
            }
            baseName = baseName.Replace(':', '_').TrimEnd('.', ' ');

            if (string.IsNullOrWhiteSpace(baseName) || baseName == "." || baseName == "..")
            {
                return "sanitized_item";
            }

            string stem = Path.GetFileNameWithoutExtension(baseName);
            if (WindowsReservedNames.Contains(baseName) || WindowsReservedNames.Contains(stem))
            {
                baseName = "_" + baseName;
            }

            return baseName;
        }

        /// <summary>
        /// Sanitizes each segment of a multi-segment relative path from a remote source before combining with baseDir.
        /// </summary>
        public static string SafePathCombineSanitized(string baseDir, string untrustedRelativePath)
        {
            if (string.IsNullOrWhiteSpace(untrustedRelativePath))
                return SafePathCombine(baseDir, "");

            string[] rawSegments = untrustedRelativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
            var safeSegments = new List<string>(rawSegments.Length);
            foreach (string seg in rawSegments)
            {
                if (seg == "." || seg == "..")
                {
                    throw new SecurityException($"[Path Traversal Blocked] Traversal token '{seg}' forbidden in '{untrustedRelativePath}'.");
                }
                safeSegments.Add(SanitizeFileName(seg));
            }

            string cleanRel = string.Join(Path.DirectorySeparatorChar, safeSegments);
            return SafePathCombine(baseDir, cleanRel);
        }

        /// <summary>
        /// Combines a remote Unix-style base directory with a relative path safely,
        /// ensuring no '../' sequences escape the remote target root.
        /// </summary>
        public static string SafeRemotePathCombine(string remoteBaseDir, string untrustedRelative)
        {
            if (string.IsNullOrEmpty(remoteBaseDir)) return untrustedRelative?.Replace('\\', '/') ?? "";

            string baseNorm = remoteBaseDir.Replace('\\', '/').TrimEnd('/');
            string relNorm = (untrustedRelative ?? "").Replace('\\', '/').TrimStart('/');

            string[] segments = relNorm.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            var safeSegments = new List<string>();

            foreach (var seg in segments)
            {
                if (seg == "." || seg == "..") continue;
                safeSegments.Add(seg);
            }

            string combined = string.Join("/", safeSegments);
            if (string.IsNullOrEmpty(combined)) return string.IsNullOrEmpty(baseNorm) ? "/" : baseNorm;
            return baseNorm + "/" + combined;
        }
    }
}
