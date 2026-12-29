// SPDX-FileCopyrightText: 2026 ReikaDE contributors
// SPDX-License-Identifier: GPL-3.0-or-later

using System.IO.Pipes;
using System.Text;
using Microsoft.Win32.SafeHandles;
using NWayland;
using NWayland.Protocols.ExtDataControlV1;
using NWayland.Protocols.Wayland;
using Reika.Shell.Surfaces;
using Reika.UI.Tests;

namespace Reika.Shell.Tests;

/// <summary>
/// A program that copies and pastes in the headless compositor, from the
/// test itself, which needs the <c>clipboard</c> privilege. Never the user's
/// clipboard: it connects to that compositor's socket only.
/// </summary>
sealed class CopyingProgram : WaylandLoop
{
    readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    WlSeat? _seat;
    ExtDataControlManagerV1? _manager;
    ExtDataControlDeviceV1? _device;
    ExtDataControlOfferV1? _offer;

    public CopyingProgram(HeadlessCompositor comp) : base(ConnectDisplay(comp.SocketPath), "Copying program") => Start();

    /// <summary>This test program's path, for the compositor's <c>[privileged]</c>.</summary>
    public static string Self => PanelTests.Resolved(Environment.ProcessPath!);

    public Task CopyAsync(string text) => CopyAsync(("text/plain;charset=utf-8", Encoding.UTF8.GetBytes(text)));

    public async Task CopyAsync(params (string Type, byte[] Data)[] data)
    {
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Post(() =>
        {
            var source = _manager!.CreateDataSource(new SourceListener(data.ToDictionary(d => d.Type, d => d.Data)));
            foreach (var (type, _) in data)
                source.Offer(type);
            _device!.SetSelection(source);
        });
    }

    /// <summary>The text on the clipboard; null when it is empty.</summary>
    public async Task<string?> PasteAsync()
    {
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        var pasted = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Post(() =>
        {
            if (_offer is null)
            {
                pasted.SetResult(null);
                return;
            }
            var pipe = new AnonymousPipeServerStream(PipeDirection.In);
            _offer.Receive("text/plain;charset=utf-8", (int)pipe.ClientSafePipeHandle.DangerousGetHandle());
            pipe.DisposeLocalCopyOfClientHandle();
            _ = Task.Run(() =>
            {
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                pasted.SetResult(reader.ReadToEnd());
            });
        });
        return await pasted.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
    }

    protected override void Global(WlRegistry registry, uint name, string @interface, uint version)
    {
        if (@interface == "wl_seat")
            _seat = WlSeat.Bind(registry, name, 1);
        else if (@interface == "ext_data_control_manager_v1")
            _manager = ExtDataControlManagerV1.Bind(registry, name, 1);
        if (_device is null && _seat is not null && _manager is not null)
            _device = _manager.GetDataDevice(_seat, new DeviceListener(this));
    }

    protected override void GlobalRemove(WlRegistry registry, uint name)
    {
    }

    protected override void Ready()
    {
        if (_device is not null)
            _ready.SetResult();
        else
            _ready.SetException(new InvalidOperationException("The compositor offers no data control."));
    }

    protected override void Release()
    {
        _offer?.Dispose();
        _device?.Dispose();
        _manager?.Dispose();
        _seat?.Dispose();
    }

    sealed class OfferListener : ExtDataControlOfferV1.Listener
    {
        protected override void Offer(ExtDataControlOfferV1 eventSender, string mimeType)
        {
        }
    }

    sealed class DeviceListener(CopyingProgram p) : ExtDataControlDeviceV1.Listener
    {
        protected override void DataOffer(ExtDataControlDeviceV1 eventSender, NewId<ExtDataControlOfferV1, ExtDataControlOfferV1.Listener> id)
            => id.GetAndConsume(new OfferListener());

        protected override void Selection(ExtDataControlDeviceV1 eventSender, ExtDataControlOfferV1? id)
        {
            p._offer?.Destroy();
            p._offer = id;
        }

        protected override void PrimarySelection(ExtDataControlDeviceV1 eventSender, ExtDataControlOfferV1? id) => id?.Destroy();

        protected override void Finished(ExtDataControlDeviceV1 eventSender)
        {
        }
    }

    sealed class SourceListener(Dictionary<string, byte[]> data) : ExtDataControlSourceV1.Listener
    {
        protected override void Send(ExtDataControlSourceV1 eventSender, string mimeType, WaylandFd fd)
        {
            var handle = new SafeFileHandle(fd.Consume(), ownsHandle: true);
            _ = Task.Run(() =>
            {
                using var stream = new FileStream(handle, FileAccess.Write, bufferSize: 0);
                stream.Write(data.GetValueOrDefault(mimeType) ?? []);
            });
        }

        protected override void Cancelled(ExtDataControlSourceV1 eventSender) => eventSender.Destroy();
    }
}
