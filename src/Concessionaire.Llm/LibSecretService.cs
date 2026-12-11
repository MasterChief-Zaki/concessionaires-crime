using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Concessionaire.Llm;

/// <summary>
/// <see cref="ISecretService"/> through libsecret (<c>libsecret-1.so.0</c>), which every GNOME and KDE
/// desktop ships, so the game needs no extra package and no NuGet dependency. It uses only the
/// non-variadic <c>*v_sync</c> calls, and checks the default collection is unlocked before using it,
/// so it never raises an unlock prompt from the game.
/// </summary>
[SupportedOSPlatform("linux")]
public sealed class LibSecretService : ISecretService
{
    private const string SchemaName = "ConcessionairesCrime.Key";

    private const string DefaultCollection = "default";

    public KeyringState Probe()
    {
        try
        {
            if (!NativeLibrary.TryLoad(Native.Secret, out _) || !NativeLibrary.TryLoad(Native.GLib, out _))
            {
                return KeyringState.Absent;
            }

            // The service first: libsecret 0.21 asserts on a null service in the collection call.
            var service = Native.secret_service_get_sync(0, IntPtr.Zero, out var error);
            FreeError(error);
            if (service == IntPtr.Zero)
            {
                return KeyringState.Absent;
            }

            try
            {
                var collection = Native.secret_collection_for_alias_sync(service, DefaultCollection, 0, IntPtr.Zero, out error);
                FreeError(error);
                if (collection == IntPtr.Zero)
                {
                    return KeyringState.Absent;
                }

                try
                {
                    return Native.secret_collection_get_locked(collection) != 0 ? KeyringState.Locked : KeyringState.Unlocked;
                }
                finally
                {
                    Native.g_object_unref(collection);
                }
            }
            finally
            {
                Native.g_object_unref(service);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return KeyringState.Absent;
        }
    }

    public void Store(string label, IReadOnlyDictionary<string, string> attributes, string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        using var call = new Call(attributes);
        var password = Marshal.StringToCoTaskMemUTF8(secret);
        try
        {
            var stored = Native.secret_password_storev_sync(call.Schema, call.Attributes, DefaultCollection, label, password, IntPtr.Zero, out var error);
            Check(error, "store");
            if (stored == 0)
            {
                throw new KeyringException("The keyring did not store the key.");
            }
        }
        finally
        {
            // The UTF-8 copy is ASCII (a normalised key), so its length is the string's.
            for (var i = 0; i < secret.Length; i++)
            {
                Marshal.WriteByte(password, i, 0);
            }

            Marshal.FreeCoTaskMem(password);
        }
    }

    public string? Lookup(IReadOnlyDictionary<string, string> attributes)
    {
        using var call = new Call(attributes);
        var found = Native.secret_password_lookupv_sync(call.Schema, call.Attributes, IntPtr.Zero, out var error);
        if (found == IntPtr.Zero)
        {
            Check(error, "read");
            return null;
        }

        try
        {
            return Marshal.PtrToStringUTF8(found);
        }
        finally
        {
            Native.secret_password_free(found);
        }
    }

    public void Clear(IReadOnlyDictionary<string, string> attributes)
    {
        using var call = new Call(attributes);
        _ = Native.secret_password_clearv_sync(call.Schema, call.Attributes, IntPtr.Zero, out var error);
        Check(error, "delete");
    }

    private static void FreeError(IntPtr error)
    {
        if (error != IntPtr.Zero)
        {
            Native.g_error_free(error);
        }
    }

    /// <summary>Throws for a GError, with its code and libsecret's message, which never holds the secret.</summary>
    private static void Check(IntPtr error, string what)
    {
        if (error == IntPtr.Zero)
        {
            return;
        }

        var details = Marshal.PtrToStructure<Native.GError>(error);
        var message = Marshal.PtrToStringUTF8(details.Message) ?? string.Empty;
        Native.g_error_free(error);
        throw new KeyringException($"The keyring could not {what} the key (code {details.Code}): {message}");
    }

    /// <summary>A schema and an attribute table for one call, freed afterwards.</summary>
    private sealed class Call : IDisposable
    {
        public Call(IReadOnlyDictionary<string, string> attributes)
        {
            ArgumentNullException.ThrowIfNull(attributes);
            var glib = NativeLibrary.Load(Native.GLib);
            var hash = NativeLibrary.GetExport(glib, "g_str_hash");
            var equal = NativeLibrary.GetExport(glib, "g_str_equal");
            var free = NativeLibrary.GetExport(glib, "g_free");

            // Schema: every attribute is a string (SECRET_SCHEMA_ATTRIBUTE_STRING is 0, a null value).
            var types = Native.g_hash_table_new_full(hash, equal, free, IntPtr.Zero);
            Attributes = Native.g_hash_table_new_full(hash, equal, free, free);
            foreach (var (name, value) in attributes)
            {
                Native.g_hash_table_insert(types, Native.g_strdup(name), IntPtr.Zero);
                Native.g_hash_table_insert(Attributes, Native.g_strdup(name), Native.g_strdup(value));
            }

            Schema = Native.secret_schema_newv(SchemaName, 0, types);
            Native.g_hash_table_unref(types);
        }

        public IntPtr Schema { get; }

        public IntPtr Attributes { get; }

        public void Dispose()
        {
            Native.g_hash_table_unref(Attributes);
            Native.secret_schema_unref(Schema);
        }
    }

    private static class Native
    {
        public const string Secret = "libsecret-1.so.0";
        public const string GLib = "libglib-2.0.so.0";
        public const string GObject = "libgobject-2.0.so.0";

        [StructLayout(LayoutKind.Sequential)]
        public struct GError
        {
            public uint Domain;
            public int Code;
            public IntPtr Message;
        }

        [DllImport(Secret)]
        public static extern IntPtr secret_service_get_sync(int flags, IntPtr cancellable, out IntPtr error);

        [DllImport(Secret)]
        public static extern IntPtr secret_collection_for_alias_sync(
            IntPtr service, [MarshalAs(UnmanagedType.LPUTF8Str)] string alias, int flags, IntPtr cancellable, out IntPtr error);

        [DllImport(Secret)]
        public static extern int secret_collection_get_locked(IntPtr collection);

        [DllImport(Secret)]
        public static extern IntPtr secret_schema_newv([MarshalAs(UnmanagedType.LPUTF8Str)] string name, int flags, IntPtr attributeTypes);

        [DllImport(Secret)]
        public static extern void secret_schema_unref(IntPtr schema);

        [DllImport(Secret)]
        public static extern int secret_password_storev_sync(
            IntPtr schema,
            IntPtr attributes,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string collection,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string label,
            IntPtr password,
            IntPtr cancellable,
            out IntPtr error);

        [DllImport(Secret)]
        public static extern IntPtr secret_password_lookupv_sync(IntPtr schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);

        [DllImport(Secret)]
        public static extern int secret_password_clearv_sync(IntPtr schema, IntPtr attributes, IntPtr cancellable, out IntPtr error);

        [DllImport(Secret)]
        public static extern void secret_password_free(IntPtr password);

        [DllImport(GLib)]
        public static extern IntPtr g_hash_table_new_full(IntPtr hash, IntPtr equal, IntPtr keyDestroy, IntPtr valueDestroy);

        [DllImport(GLib)]
        public static extern int g_hash_table_insert(IntPtr table, IntPtr key, IntPtr value);

        [DllImport(GLib)]
        public static extern void g_hash_table_unref(IntPtr table);

        [DllImport(GLib)]
        public static extern IntPtr g_strdup([MarshalAs(UnmanagedType.LPUTF8Str)] string text);

        [DllImport(GLib)]
        public static extern void g_error_free(IntPtr error);

        [DllImport(GObject)]
        public static extern void g_object_unref(IntPtr instance);
    }
}
