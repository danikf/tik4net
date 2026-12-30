using System;
using System.Collections.Generic;
using System.Globalization;

namespace tik4net.Objects.TikSystem
{
    /// <summary>
    /// /file — user-space file list on the router. Displays files stored on the router's flash/disk,
    /// including uploaded files, logs, and installed packages (.npk). Package files additionally expose
    /// architecture, build time, name, and version fields. File contents can be read and written for
    /// small text files; a whole file of any kind is moved by <see cref="FileConnectionExtensions.DownloadFile"/> and
    /// <see cref="FileConnectionExtensions.UploadFile"/>.
    /// </summary>
    [TikEntity("/file")]
    public class File
    {
        /// <summary>
        /// .id — primary key of the row.
        /// </summary>
        [TikProperty(".id", IsReadOnly = true, IsMandatory = true)]
        public string? Id { get; private set; }

        /// <summary>
        /// name — file name (including path for files in sub-directories). Writable: renaming a file
        /// is done by setting a new name value.
        /// </summary>
        [TikProperty("name", WinboxLabel = "File Name")]
        public TikField<string?> Name { get; set; }

        /// <summary>
        /// type — file type as reported by RouterOS (e.g. "directory", "package", ".txt file",
        /// "config file"). Read-only.
        /// </summary>
        [TikProperty("type", IsReadOnly = true, WinboxLabel = "Type")]
        public TikField<string?> Type { get; private set; }

        /// <summary>
        /// size — file size in bytes. Read-only.
        /// </summary>
        [TikProperty("size", IsReadOnly = true, WinboxLabel = "Size")]
        public TikField<long?> Size { get; private set; }

        /// <summary>
        /// creation-time — date and time the file was created. Read-only.
        /// Deprecated in RouterOS 7.16 in favour of <see cref="LastModified"/>.
        /// Read from either spelling (7.x <c>2026-07-25 10:24:52</c>, 6.x <c>jul/25/2026 10:24:52</c>); no time zone is applied
        /// (<see cref="DateTimeKind.Unspecified"/>).
        /// </summary>
        [TikProperty("creation-time", IsReadOnly = true, MaxRouterOs = "6")]
        public TikField<DateTime?> CreationTime { get; private set; }

        /// <summary>
        /// last-modified — date and time of file creation or most recent modification (RouterOS 7.16+).
        /// Read-only.
        /// Read from either spelling (7.x <c>2026-07-25 10:24:52</c>, 6.x <c>jul/25/2026 10:24:52</c>); no time zone is applied
        /// (<see cref="DateTimeKind.Unspecified"/>).
        /// </summary>
        [TikProperty("last-modified", IsReadOnly = true, WinboxLabel = "Last Modified", MinRouterOs = "7")]
        public TikField<DateTime?> LastModified { get; private set; }

        /// <summary>
        /// contents — the text of the file. Writable up to 60 KB; the API prints it only for a file under 4096 bytes. For a
        /// larger or a binary file use <see cref="FileConnectionExtensions.DownloadFile"/>.
        /// <para>
        /// Marked <see cref="TikPropertyAttribute.IsFreeText"/>: a file body routinely contains <c>;</c>,
        /// <c>=</c> and newlines — the very characters RouterOS's unescaped <c>as-value</c> output uses as
        /// separators — so on CLI transports the whole entity is read through <c>:serialize to=json</c>
        /// instead. Without it, one HTML or JS file silently swallowed the rest of the listing
        /// (measured on 7.23.2: 27 rows over the API, 1 over every CLI transport).
        /// </para>
        /// </summary>
        [TikProperty("contents", IsFreeText = true, WinboxLabel = "Contents")]
        public TikField<string?> Contents { get; set; }

        /// <summary>
        /// package-architecture — target CPU architecture of an .npk package file (e.g. "arm", "mipsbe").
        /// Only present for package files. Read-only.
        /// </summary>
        [TikProperty("package-architecture", IsReadOnly = true)]
        public TikField<string?> PackageArchitecture { get; private set; }

        /// <summary>
        /// package-built-time — build timestamp of an .npk package file. Only present for package files.
        /// Read-only.
        /// </summary>
        [TikProperty("package-built-time", IsReadOnly = true)]
        public TikField<string?> PackageBuiltTime { get; private set; }

        /// <summary>
        /// package-name — installable package name from an .npk file (e.g. "wireless", "security").
        /// Only present for package files. Read-only.
        /// </summary>
        [TikProperty("package-name", IsReadOnly = true)]
        public TikField<string?> PackageName { get; private set; }

        /// <summary>
        /// package-version — version string of an .npk package file (e.g. "7.14.3").
        /// Only present for package files. Read-only.
        /// </summary>
        [TikProperty("package-version", IsReadOnly = true)]
        public TikField<string?> PackageVersion { get; private set; }

        /// <inheritdoc/>
        public override string ToString()
        {
            return string.Format(CultureInfo.InvariantCulture, "{0} ({1}, {2} bytes)", Name, Type, Size);
        }
    }
}
