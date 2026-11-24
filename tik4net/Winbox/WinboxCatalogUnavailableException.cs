using System;

namespace tik4net.Winbox
{
    /// <summary>
    /// The router's <c>.jg</c> menu catalog could not be assembled into one the connection can answer from: no plugin
    /// list and none remembered, no plugin that parsed, or a channel that stopped answering part-way through the
    /// fetch. Raised by <see cref="WinboxJgCatalog.Load"/>, and the open that called it fails rather than runs on the
    /// built-in seed table.
    /// </summary>
    /// <remarks>
    /// <para>Why an open must not carry on without the catalog: the seeds still map most paths, so every command still
    /// answers — but whether a window is a singleton, which fields are counters (the getall stats bit behind firewall
    /// <c>bytes</c>/<c>packets</c>) and how a monitor streams are read from the catalog alone, and without it they all
    /// answer "no". The caller gets plausible wrong values rather than an error.</para>
    /// <para>The open treats it as transient (<see cref="Connection.TikOpenRetry.IsTransientNativeOpenFailure"/>): a
    /// channel that stopped during the fetch never answers again, while a new one to the same router does, and the
    /// plugins already fetched are on disk for it. What is left after the last attempt reaches the caller inside a
    /// <see cref="TikConnectionLoginException"/>, the type every other failure of an open arrives as.</para>
    /// </remarks>
    internal sealed class WinboxCatalogUnavailableException : Exception
    {
        internal WinboxCatalogUnavailableException(string reason)
            : base("The session opened, but the router's WinBox menu catalog (.jg) could not be read: " + reason
                + ". Without it singleton windows, counter fields and monitors read wrong values, so the connection was "
                + "not opened. TikWireTrace channel 'wbx.catalog' shows each step of the fetch.")
        {
        }
    }
}
