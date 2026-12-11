using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Screenbox.Interop.LibVLC.Core;

/// <summary>
/// VLC object variables and callbacks.
/// </summary>
/// <remarks>
/// Native bindings for <c>vlc_variables.h</c>.
/// <para>
/// Reference: <a href="https://github.com/videolan/vlc/blob/3.0.x/include/vlc_variables.h">vlc_variables.h</a>
/// </para>
/// </remarks>
internal partial class VlcVariables
{
    internal partial struct Native
    {
        [LibraryImport(Constants.CoreLibraryName, EntryPoint = "var_Create", StringMarshalling = StringMarshalling.Utf8)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int VarCreate(IntPtr obj, string name, VlcVariableType type);

        [LibraryImport(Constants.CoreLibraryName, EntryPoint = "var_SetChecked", StringMarshalling = StringMarshalling.Utf8)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int VarSetChecked(IntPtr obj, string name, VlcVariableType type, VlcValue val);

        [LibraryImport(Constants.CoreLibraryName, EntryPoint = "var_GetChecked", StringMarshalling = StringMarshalling.Utf8)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int VarGetChecked(IntPtr obj, string name, VlcVariableType type, out VlcValue val);

        [LibraryImport(Constants.CoreLibraryName, EntryPoint = "var_Inherit", StringMarshalling = StringMarshalling.Utf8)]
        [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
        internal static partial int VarInherit(IntPtr obj, string name, VlcVariableType type, out VlcValue val);

        /// <summary>
        /// Set the value of an integer variable.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <param name="value">The new integer value of this variable.</param>
        /// <returns>The result of the operation.</returns>
        internal static int SetInteger(IntPtr obj, string name, long value)
        {
            return Native.VarSetChecked(obj, name, VlcVariableType.Integer, new VlcValue { Integer = value });
        }

        /// <summary>
        /// Set the value of an boolean variable.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <param name="value">The new boolean value of this variable.</param>
        /// <returns>The result of the operation.</returns>
        internal static int SetBool(IntPtr obj, string name, bool value)
        {
            return Native.VarSetChecked(obj, name, VlcVariableType.Bool, new VlcValue() { Boolean = value });
        }

        /// <summary>
        /// Set the value of a float variable.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <param name="value">The new float value of this variable.</param>
        /// <returns>The result of the operation.</returns>
        internal static int SetFloat(IntPtr obj, string name, float value)
        {
            return Native.VarSetChecked(obj, name, VlcVariableType.Float, new VlcValue { Float = value });
        }

        /// <summary>
        /// Set the value of a string variable.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <param name="value">The new string value of this variable.</param>
        /// <returns>The result of the operation.</returns>
        internal static int SetString(IntPtr obj, string name, string value)
        {
            IntPtr nativeValue = Marshal.StringToCoTaskMemUTF8(value);
            try
            {
                return Native.VarSetChecked(obj, name, VlcVariableType.String, new VlcValue() { String = nativeValue });
            }
            finally
            {
                Marshal.FreeCoTaskMem(nativeValue);
            }
        }

        /// <summary>
        /// Get an integer value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The integer value of the variable.</returns>
        internal static long GetInteger(IntPtr obj, string name)
        {
            return Native.VarGetChecked(obj, name, VlcVariableType.Integer, out var val) == (int)VlcReturnCode.Success
                ? val.Integer
                : 0;
        }

        /// <summary>
        /// Get a boolean value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The boolean value of the variable.</returns>
        internal static bool GetBool(IntPtr obj, string name)
        {
            return Native.VarGetChecked(obj, name, VlcVariableType.Bool, out var val) == (int)VlcReturnCode.Success
                ? val.Boolean
                : false;
        }

        /// <summary>
        /// Get a float value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The float value of the variable.</returns>
        internal static float GetFloat(IntPtr obj, string name)
        {
            return Native.VarGetChecked(obj, name, VlcVariableType.Float, out var val) == (int)VlcReturnCode.Success
                ? val.Float
                : 0.0f;
        }

        /// <summary>
        /// Get a string value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The string value of the variable.</returns>
        internal static string GetString(IntPtr obj, string name)
        {
            return Native.VarGetChecked(obj, name, VlcVariableType.String, out var val) == (int)VlcReturnCode.Success
                ? Marshal.PtrToStringUTF8(val.String) ?? string.Empty
                : string.Empty;
        }

        internal static string? GetNonEmptyString(IntPtr obj, string name)
        {
            return Native.VarGetChecked(obj, name, VlcVariableType.String, out var val) == (int)VlcReturnCode.Success
                ? Marshal.PtrToStringUTF8(val.String)
                : null;
        }

        /// <summary>
        /// Create a integer variable with inherit and get its value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The integer value of the variable.</returns>
        internal static long CreateGetInteger(IntPtr obj, string name)
        {
            _ = Native.VarCreate(
                    obj,
                    name,
                    VlcVariableType.Integer | VlcVariableType.DoInherit);

            return GetInteger(obj, name);
        }

        /// <summary>
        /// Create a boolean variable with inherit and get its value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The boolean value of the variable.</returns>
        internal static bool CreateGetBool(IntPtr obj, string name)
        {
            _ = Native.VarCreate(
                    obj,
                    name,
                    VlcVariableType.Bool | VlcVariableType.DoInherit);

            return GetBool(obj, name);
        }

        /// <summary>
        /// Create a float variable with inherit and get its value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The float value of the variable.</returns>
        internal static float CreateGetFloat(IntPtr obj, string name)
        {
            _ = Native.VarCreate(
                    obj,
                    name,
                    VlcVariableType.Float | VlcVariableType.DoInherit);

            return GetFloat(obj, name);
        }

        /// <summary>
        /// Create a string variable with inherit and get its value.
        /// </summary>
        /// <param name="obj">The object that holds the variable.</param>
        /// <param name="name">The name of the variable.</param>
        /// <returns>The string value of the variable.</returns>
        internal static string CreateGetString(IntPtr obj, string name)
        {
            _ = Native.VarCreate(
                    obj,
                    name,
                    VlcVariableType.String | VlcVariableType.DoInherit);

            return GetString(obj, name);
        }

        //internal static bool InheritBool(IntPtr obj, string name)
        //{
        //    if (Native.VarInherit(obj, name, VlcVariableType.Bool, out var val) != (int)VlcReturnCode.Success)
        //    {
        //        val.Boolean = false;
        //    }

        //    return val.Boolean;
        //}

        //internal static long InheritInteger(IntPtr obj, string name)
        //{
        //    if (Native.VarInherit(obj, name, VlcVariableType.Integer, out var val) != (int)VlcReturnCode.Success)
        //    {
        //        val.Integer = 0;
        //    }

        //    return val.Integer;
        //}

        //internal static float InheritFloat(IntPtr obj, string name)
        //{
        //    if (Native.VarInherit(obj, name, VlcVariableType.Float, out var val) != (int)VlcReturnCode.Success)
        //    {
        //        val.Float = 0.0f;
        //    }

        //    return val.Float;
        //}

        //internal static string? InheritString(IntPtr obj, string name)
        //{

        //}
    }
}
