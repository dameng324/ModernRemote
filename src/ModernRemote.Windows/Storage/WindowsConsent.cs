using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Windows.Foundation;
using Windows.Security.Credentials.UI;
using WinRT;

namespace ModernRemote.Storage;

internal static class WindowsConsent
{
    private static readonly Guid FactoryId = new("39e050c3-4e74-441a-8dc0-b81104df949c");
    private static readonly Guid OperationId = new("fd596ffd-2318-558f-9dbe-d21df43764a5");
    private static readonly Guid AsyncInfoId = new("00000036-0000-0000-c000-000000000046");
    private static readonly StrategyBasedComWrappers Wrappers = new();

    internal static async Task<UserConsentVerificationResult> VerifyAsync(nint window, string message, CancellationToken cancellation)
    {
        var operation = Request(window, message);
        try
        {
            var completion = new ConsentCompletion();
            var handler = Wrappers.GetOrCreateComInterfaceForObject(completion, CreateComInterfaceFlags.None);
            try { AttachCompletion(operation, handler); }
            finally { Marshal.Release(handler); }
            using var registration = cancellation.Register(() =>
            {
                Cancel(operation);
                completion.Result.TrySetCanceled(cancellation);
            });
            return await completion.Result.Task.ConfigureAwait(false);
        }
        finally { Marshal.Release(operation); }
    }

    // The SDK interop helper dynamically casts this particular IAsyncOperation<T>. Use the
    // concrete WinRT ABI so the result can be retrieved in both NativeAOT and JIT builds.
    private static unsafe nint Request(nint window, string message)
    {
        using var factory = ActivationFactory.Get("Windows.Security.Credentials.UI.UserConsentVerifier", FactoryId);
        var text = MarshalString.FromManaged(message);
        try
        {
            var pointer = factory.ThisPtr;
            var id = OperationId;
            var request = (delegate* unmanaged[Stdcall]<nint, nint, nint, Guid*, nint*, int>)(*(nint**)pointer)[6];
            nint operation;
            Marshal.ThrowExceptionForHR(request(pointer, window, text, &id, &operation));
            return operation;
        }
        finally { MarshalString.DisposeAbi(text); }
    }

    private static unsafe void AttachCompletion(nint operation, nint handler)
    {
        var id = ConsentCompletion.InterfaceId;
        Marshal.ThrowExceptionForHR(Marshal.QueryInterface(handler, in id, out var completion));
        try
        {
            var setCompleted = (delegate* unmanaged[Stdcall]<nint, nint, int>)(*(nint**)operation)[6];
            Marshal.ThrowExceptionForHR(setCompleted(operation, completion));
        }
        finally { Marshal.Release(completion); }
    }

    private static unsafe void Cancel(nint operation)
    {
        if (Marshal.QueryInterface(operation, in AsyncInfoId, out var info) < 0)
            return;
        try
        {
            var cancel = (delegate* unmanaged[Stdcall]<nint, int>)(*(nint**)info)[9];
            _ = cancel(info);
        }
        finally { Marshal.Release(info); }
    }
}

[GeneratedComInterface(Options = ComInterfaceOptions.ManagedObjectWrapper)]
[Guid(ConsentCompletion.Id)]
internal partial interface IConsentCompletion
{
    [PreserveSig] int Invoke(nint operation, AsyncStatus status);
}

[GeneratedComClass]
internal sealed partial class ConsentCompletion : IConsentCompletion
{
    internal const string Id = "0cffc6c9-4c2b-5cd4-b38c-7b8df3ff5afb";
    internal static readonly Guid InterfaceId = new(Id);
    internal TaskCompletionSource<UserConsentVerificationResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public unsafe int Invoke(nint operation, AsyncStatus status)
    {
        if (status == AsyncStatus.Canceled)
            Result.TrySetCanceled();
        else
        {
            try
            {
                var getResults = (delegate* unmanaged[Stdcall]<nint, UserConsentVerificationResult*, int>)(*(nint**)operation)[8];
                UserConsentVerificationResult result;
                Marshal.ThrowExceptionForHR(getResults(operation, &result));
                if (status != AsyncStatus.Completed)
                    throw new InvalidOperationException($"Unexpected Windows Hello status: {status}.");
                Result.TrySetResult(result);
            }
            catch (Exception e) { Result.TrySetException(e); }
        }
        return 0;
    }
}
