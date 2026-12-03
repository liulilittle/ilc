namespace Il2Cpp.Transpiler.Emit;

//------------------------------------------------------------------------------
// MethodMap.IO -- System.IO icall mappings (streamio.h).
// Owners: System.IO.File / System.IO.Directory / System.IO.Path /
// System.IO.FileInfo
// (multi-owner domain: dispatch on `owner` first, then `name`).
//
// System.IO.FileInfo (M6 object closure -- the StringReader/StringWriter
// precedent, il2cpp_io.h): the runtime owns the System_IO_FileInfo_class
// descriptor (Il2CppFileInfoObject: header + path GC-ref slot) and the
// object icalls below. Generated newobj allocates through
// il2cpp_object_new(&System_IO_FileInfo_class) -- the CodeGenerator.cs:1491
// default emits exactly this mangled global symbol, so NO BclAllocExpr entry
// is required.
//------------------------------------------------------------------------------
public static partial class MethodRefResolver
{
    private static ResolvedMethod? TryMapIO(string owner, string name, byte[] ps, int count, byte[]? genArgs,
        string? receiverType, bool receiverIsAddress, string? arg0Type, string? arg1Type)
    {
        switch (owner)
        {
            case "System.IO.File":
                switch (name)
                {
                    case "Exists": return I("il2cpp::runtime::icall_file_exists", 1, true, false, false);
                    case "Delete": return I("il2cpp::runtime::icall_file_delete", 1, false, false, false);
                    case "WriteAllText": return I("il2cpp::runtime::icall_file_write_all_text", 2, false, false, false);
                    case "AppendAllText": return I("il2cpp::runtime::icall_file_append_all_text", 2, false, false, false);
                    case "ReadAllText": return I("il2cpp::runtime::icall_file_read_all_text", 1, true, true, false);
                    // P1 IO-symmetry (2026-09-19): File.ReadAllBytes/WriteAllBytes
                    // -- previously unmapped (the generated call referenced an
                    // undeclared symbol). ReadAllBytes returns System.Byte[]
                    // (net48: throws when the file cannot be opened; the runtime
                    // signals failure with null, the M3 convention). WriteAllBytes
                    // takes the byte[] with the "a" (Il2CppArray*) cast; a null
                    // array writes an empty file (net48 throws ArgumentNullException
                    // -- the runtime follows the WriteAllText null-contents shape).
                    case "ReadAllBytes": return I("il2cpp::runtime::icall_file_read_all_bytes", 1, true, true, false, returnTypeName: "System.Byte[]");
                    case "WriteAllBytes": return I("il2cpp::runtime::icall_file_write_all_bytes", 2, false, false, false, new[] { "", "a" });
                    case "WriteAllLines": return I("il2cpp::runtime::icall_file_write_all_lines", 2, false, false, false);
                    case "AppendAllLines":
                        // AppendAllLines(string, IEnumerable<string>):
                        //   count==2, ps[0]=string(0x0E), ps[1]=IEnumerable<string>(CLASS 0x12)
                        // AppendAllLines(string, IEnumerable<string>, Encoding):
                        //   count==3, trailing Encoding dropped (UTF-8 only).
                        if (count == 2)
                            return I("il2cpp::runtime::icall_file_append_all_lines", 2, false, false, false,
                                new[] { "", "a" });
                        if (count == 3)
                            return I("il2cpp::runtime::icall_file_append_all_lines", 2, false, false, false,
                                new[] { "", "a" }, appendLiterals: new[] { "drop" });
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.AppendAllLines with {count} " +
                            "param(s) -- net48 has (string, IEnumerable<string>) and " +
                            "(string, IEnumerable<string>, Encoding) [Reference Source file.cs]");
                    case "Decrypt":
                        // File.Decrypt(path): no-op in this runtime -- no EFS/ACL
                        // model. Returns status 0 (silent success) for non-null path.
                        if (count == 1 && ps.Length == 1 && ps[0] == 0x0E)
                            return I("il2cpp::runtime::icall_file_decrypt", 1, true, false, false);
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Decrypt with {count} " +
                            "param(s) -- net48 has (string) [Reference Source file.cs]");
                    case "Encrypt":
                        // File.Encrypt(path): no-op in this runtime -- no EFS/ACL
                        // model. Returns status 0 (silent success) for non-null path.
                        if (count == 1 && ps.Length == 1 && ps[0] == 0x0E)
                            return I("il2cpp::runtime::icall_file_encrypt", 1, true, false, false);
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Encrypt with {count} " +
                            "param(s) -- net48 has (string) [Reference Source file.cs]");
                    case "ReadAllLines": return I("il2cpp::runtime::icall_file_read_all_lines", 1, true, true, false);
                    case "ReadLines":
                        // File.ReadLines(path) / ReadLines(path, Encoding):
                        // this runtime models it as ReadAllLines (full string[]
                        // snapshot); Encoding arg dropped (UTF-8 only).
                        if (count == 1)
                            return I("il2cpp::runtime::icall_file_read_lines", 1, true, true, false);
                        if (count == 2)
                            return I("il2cpp::runtime::icall_file_read_lines", 1, true, true, false,
                                appendLiterals: new[] { "drop" });
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.ReadLines with {count} " +
                            "param(s) -- net48 has (string) and (string, Encoding) [Reference Source file.cs]");
                    case "GetAccessControl":
                        // File.GetAccessControl(path) / GetAccessControl(path,
                        // AccessControlSections): no ACL model in this runtime.
                        // Cannot construct System.Security.AccessControl.FileSecurity
                        // or return file security info; LOUD per MethodMap.StreamIO.cs
                        // (FileStream.GetAccessControl/SetAccessControl).
                        throw new NotSupportedException(
                            $"LOUD whitelist (no ACL model): File.GetAccessControl with {count} " +
                            "param(s) -- the runtime has no System.Security.AccessControl.FileSecurity " +
                            "model [Reference Source file.cs]");
                    case "SetAccessControl":
                        // File.SetAccessControl(path, FileSecurity): no ACL model
                        // in this runtime. Cannot apply FileSecurity to a path;
                        // LOUD per MethodMap.StreamIO.cs.
                        throw new NotSupportedException(
                            $"LOUD whitelist (no ACL model): File.SetAccessControl -- " +
                            "the runtime has no System.Security.AccessControl.FileSecurity " +
                            "model [Reference Source file.cs]");
                    // M7 io3 (2026-08-08): the File full-API gap closures
                    // (io.cpp: icall_file_copy / icall_file_copy_overwrite /
                    // icall_file_move / icall_file_get_attributes /
                    // icall_file_set_attributes / icall_file_get_last_write_time).
                    // All follow the il2cpp_io.h conventions: 0 success /
                    // non-zero failure (-1 null path), value funcs 0 on
                    // failure; the status ints the .NET methods discard are
                    // dropped (ReturnsValue false).
                    case "Copy":
                        if (ps.Length == 2)
                            return I("il2cpp::runtime::icall_file_copy", 2, false, false, false);
                        if (ps.Length == 3)
                            return I("il2cpp::runtime::icall_file_copy_overwrite", 3, false, false, false);
                        // net48 has exactly File.Copy(string,string) and
                        // File.Copy(string,string,bool) -- any other arity is
                        // not a net48 overload (whitelist category 4), so this
                        // guard is unreachable from net48-compiled IL.
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Copy with {ps.Length} " +
                            "param(s) -- net48 has only (string,string) and (string,string,bool) " +
                            "[Reference Source file.cs:85,110]");
                    case "Move":
                        if (ps.Length == 2)
                            return I("il2cpp::runtime::icall_file_move", 2, false, false, false);
                        // net48 has exactly File.Move(string,string) -- any
                        // other arity is not a net48 overload (whitelist
                        // category 4).
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Move with {ps.Length} " +
                            "param(s) -- net48 has only (string,string) [Reference Source file.cs:1222]");
                    case "GetAttributes":
                        return I("il2cpp::runtime::icall_file_get_attributes", 1, true, false, false);
                    case "SetAttributes":
                        return I("il2cpp::runtime::icall_file_set_attributes", 2, false, false, false);
                    case "GetLastWriteTime":
                        // DateTime result -- "dt" result kind (the emitter's
                        // value-type temp carrier, DateTime precedent).
                        return I("il2cpp::runtime::icall_file_get_last_write_time", 1, true, false, false, null, "dt");
                    case "GetLastWriteTimeUtc":
                        return I("il2cpp::runtime::icall_file_get_last_write_time_utc", 1, true, false, false, null, "dt");
                    // 轮 105: the other two FILETIME slots in both flavours.
                    // Same icall family, same "dt" carrier.
                    case "GetCreationTime":
                        return I("il2cpp::runtime::icall_file_get_creation_time", 1, true, false, false, null, "dt");
                    case "GetCreationTimeUtc":
                        return I("il2cpp::runtime::icall_file_get_creation_time_utc", 1, true, false, false, null, "dt");
                    case "GetLastAccessTime":
                        return I("il2cpp::runtime::icall_file_get_last_access_time", 1, true, false, false, null, "dt");
                    case "GetLastAccessTimeUtc":
                        return I("il2cpp::runtime::icall_file_get_last_access_time_utc", 1, true, false, false, null, "dt");
                    // 轮 105: the setters (void return -- the status int the
                    // .NET methods discard is dropped, ReturnsValue false).
                    case "SetCreationTime":
                        return I("il2cpp::runtime::icall_file_set_creation_time", 2, false, false, false, new[] { "", "dt" });
                    case "SetCreationTimeUtc":
                        return I("il2cpp::runtime::icall_file_set_creation_time_utc", 2, false, false, false, new[] { "", "dt" });
                    case "SetLastAccessTime":
                        return I("il2cpp::runtime::icall_file_set_last_access_time", 2, false, false, false, new[] { "", "dt" });
                    case "SetLastAccessTimeUtc":
                        return I("il2cpp::runtime::icall_file_set_last_access_time_utc", 2, false, false, false, new[] { "", "dt" });
                    case "SetLastWriteTime":
                        return I("il2cpp::runtime::icall_file_set_last_write_time", 2, false, false, false, new[] { "", "dt" });
                    case "SetLastWriteTimeUtc":
                        return I("il2cpp::runtime::icall_file_set_last_write_time_utc", 2, false, false, false, new[] { "", "dt" });
                    // 轮 106: the nine File factory members. net48's bodies are
                    // pure forwards to a FileStream / StreamReader /
                    // StreamWriter ctor (file.cs:29-132,643-646), so each arm
                    // targets the matching FACTORY icall, which allocates the
                    // object and runs that ctor (the throw-chain contract is
                    // inherited). The result is a reference type -> rr=true,
                    // returnTypeName for chained member resolution.
                    // The dropped args (bufferSize / FileOptions / FileShare)
                    // do not change bytes or open mode on this runtime.
                    case "CreateText":
                        return I("il2cpp::runtime::icall_file_create_text", 1, true, true, false,
                            new[] { "", "" }, null, returnTypeName: "System.IO.StreamWriter");
                    case "AppendText":
                        return I("il2cpp::runtime::icall_file_append_text", 1, true, true, false,
                            new[] { "", "" }, null, returnTypeName: "System.IO.StreamWriter");
                    case "OpenText":
                        return I("il2cpp::runtime::icall_file_open_text", 1, true, true, false,
                            new[] { "", "" }, null, returnTypeName: "System.IO.StreamReader");
                    case "OpenRead":
                        return I("il2cpp::runtime::icall_file_open_read", 1, true, true, false,
                            new[] { "", "" }, null, returnTypeName: "System.IO.FileStream");
                    case "OpenWrite":
                        return I("il2cpp::runtime::icall_file_open_write", 1, true, true, false,
                            new[] { "", "" }, null, returnTypeName: "System.IO.FileStream");
                    case "Create":
                        // (string), (string,int) and (string,int,FileOptions):
                        // the bufferSize validates > 0 (net48) and is otherwise
                        // dropped; FileOptions is dropped.
                        if (ps.Length == 1 && ps[0] == 0x0E)
                            return I("il2cpp::runtime::icall_file_create", 1, true, true, false,
                                new[] { "", "" }, null, returnTypeName: "System.IO.FileStream");
                        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x08)
                            return I("il2cpp::runtime::icall_file_create_buffered", 2, true, true, false,
                                new[] { "", "", "i" }, null, returnTypeName: "System.IO.FileStream");
                        if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x08 && ps[2] == 0x11)
                            return I("il2cpp::runtime::icall_file_create_buffered", 3, true, true, false,
                                new[] { "", "", "i", "drop" }, null, returnTypeName: "System.IO.FileStream");
                        // (string,int,FileOptions,FileSecurity): the trailing
                        // FileSecurity arg (a CLASS) is dropped -- this runtime
                        // has no ACL model (the FileSecurity members are a
                        // separate gap set).
                        if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x08 && ps[2] == 0x11 && ps[3] == 0x12)
                            return I("il2cpp::runtime::icall_file_create_buffered", 4, true, true, false,
                                new[] { "", "", "i", "drop", "drop" }, null, returnTypeName: "System.IO.FileStream");
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Create with {ps.Length} " +
                            "param(s) -- net48 has (string), (string,int), (string,int,FileOptions) and " +
                            "(string,int,FileOptions,FileSecurity) [Reference Source file.cs:62,69,72]");
                    case "Open":
                        // (string, FileMode), (string, FileMode, FileAccess)
                        // and (string, FileMode, FileAccess, FileShare).
                        // FileMode/FileAccess/FileShare are enums (VALUETYPE
                        // 0x11); the runtime takes int32 ("i" cast).
                        if (ps.Length == 2 && ps[0] == 0x0E && ps[1] == 0x11)
                            return I("il2cpp::runtime::icall_file_open", 2, true, true, false,
                                new[] { "", "", "i" }, null, returnTypeName: "System.IO.FileStream");
                        if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x11)
                            return I("il2cpp::runtime::icall_file_open_access", 3, true, true, false,
                                new[] { "", "", "i", "i" }, null, returnTypeName: "System.IO.FileStream");
                        if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x11 && ps[2] == 0x11 && ps[3] == 0x11)
                            return I("il2cpp::runtime::icall_file_open_access", 4, true, true, false,
                                new[] { "", "", "i", "i", "drop" }, null, returnTypeName: "System.IO.FileStream");
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Open with {ps.Length} " +
                            "param(s) -- net48 has (string,FileMode), (string,FileMode,FileAccess) and " +
                            "(string,FileMode,FileAccess,FileShare) [Reference Source file.cs:126,129,132]");
                    case "Replace":
                        // File.Replace(sourceFile, destinationFile, backupFileName?):
                        // net48 semantics (oracle-measured) -- a null source/destination
                        // throws ArgumentNullException, a missing destination throws
                        // FileNotFoundException and leaves the source untouched, and the
                        // destination's old bytes move to backupFileName. The 3-arg
                        // overload therefore forwards the backup name; the bool of the
                        // 4-arg form (ignoreMetadataErrors) is dropped.
                        if (ps.Length == 3 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x0E)
                            return I("il2cpp::runtime::icall_file_replace_backup", 3, false, false, false,
                                new[] { "", "", "" });
                        if (ps.Length == 4 && ps[0] == 0x0E && ps[1] == 0x0E && ps[2] == 0x0E && ps[3] == 0x02)
                            return I("il2cpp::runtime::icall_file_replace_backup", 3, false, false, false,
                                new[] { "", "", "" }, appendLiterals: new[] { "drop" });
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): File.Replace with {ps.Length} " +
                            "param(s) -- net48 has (string,string,string) and (string,string,string,bool) " +
                            "[Reference Source file.cs:136,141]");
                    default: return null;
                }
            case "System.IO.Directory":
                switch (name)
                {
                    case "CreateDirectory":
                        // The .NET return value (DirectoryInfo) is not modeled; the
                        // runtime icall returns a status int that callers discard.
                        return I("il2cpp::runtime::icall_directory_create_directory", 1, false, false, false);
                    case "Exists": return I("il2cpp::runtime::icall_directory_exists", 1, true, false, false);
                    case "Delete":
                        // 1-arg Delete(path): maps to the non-recursive icall
                        // (a missing path is a status error -- M3 convention).
                        if (count == 1)
                            return I("il2cpp::runtime::icall_directory_delete", 1, false, false, false);
                        // 2-arg Delete(path, recursive): the recursive icall
                        // (iocase, rtdel-b23 -- icall_directory_delete_recursive,
                        // il2cpp_io.h). "s" casts the managed string to
                        // Il2CppString* (the icall's path shape); the bool
                        // travels as an int32 carrier with the "" raw
                        // passthrough (icall_file_copy_overwrite's overwrite
                        // flag convention). A non-empty tree with
                        // recursive==0 is a status error (tree intact), with
                        // recursive!=0 the whole tree is removed; null path
                        // is a status error.
                        if (count == 2)
                            return I("il2cpp::runtime::icall_directory_delete_recursive", 2, false, false, false,
                                new[] { "s", "" });
                        // net48 has exactly Directory.Delete(string) and
                        // Delete(string,bool) -- any other arity is not a net48
                        // overload (whitelist category 4).
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): Directory.Delete with {count} " +
                            "param(s) -- net48 has only (string) and (string,bool) " +
                            "[Reference Source directory.cs:1281,1290]");
                    // nb2 DIR-FILES: Directory.GetFiles / GetDirectories /
                    // GetCurrentDirectory -- all four arms were missing
                    // (phantom symbols, nb2 red probe). GetFiles/GetDirectories
                    // share one runtime entry per name with defaulted trailing
                    // params (path / path+pattern / path+pattern+SearchOption);
                    // the SearchOption enum slot is an int32 carrier ("i").
                    // GetCurrentDirectory reuses the Environment icall.
                    case "GetCurrentDirectory":
                        return I("il2cpp::runtime::icall_environment_get_current_directory", 0, true, true, false,
                            returnTypeName: "System.String");
                    case "GetFiles":
                        if (count == 1)
                            return I("il2cpp::runtime::icall_directory_get_files", 1, true, true, false,
                                returnTypeName: "System.String[]");
                        if (count == 2)
                            return I("il2cpp::runtime::icall_directory_get_files", 2, true, true, false,
                                returnTypeName: "System.String[]");
                        if (count == 3)
                            return I("il2cpp::runtime::icall_directory_get_files", 3, true, true, false,
                                new[] { "", "", "i" }, returnTypeName: "System.String[]");
                        // net48 has exactly GetFiles(string), (string,string) and
                        // (string,string,SearchOption) -- any other arity is not a
                        // net48 overload (whitelist category 4).
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): Directory.GetFiles with {count} " +
                            "param(s) -- net48 has only (string), (string,string) and (string,string,SearchOption) " +
                            "[Reference Source directory.cs:594,608,624]");
                    case "GetDirectories":
                        if (count == 1)
                            return I("il2cpp::runtime::icall_directory_get_directories", 1, true, true, false,
                                returnTypeName: "System.String[]");
                        if (count == 2)
                            return I("il2cpp::runtime::icall_directory_get_directories", 2, true, true, false,
                                returnTypeName: "System.String[]");
                        if (count == 3)
                            return I("il2cpp::runtime::icall_directory_get_directories", 3, true, true, false,
                                new[] { "", "", "i" }, returnTypeName: "System.String[]");
                        // net48 has exactly GetDirectories(string),
                        // (string,string) and (string,string,SearchOption) -- any
                        // other arity is not a net48 overload (whitelist
                        // category 4).
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): Directory.GetDirectories with " +
                            $"{count} param(s) -- net48 has only (string), (string,string) and " +
                            "(string,string,SearchOption) [Reference Source directory.cs:666,680,696]");
                    default: throw new NotSupportedException(
                        $"LOUD whitelist (batch 167 sync-completion model has no Directory surface): " +
                        $"System.IO.Directory.{name} -- " +
                        "non-model-expressable owner, reject at transpile time [Reference Source mscorlib/system/io/directory.cs]");
                }
            case "System.IO.Path":
                switch (name)
                {
                    case "Combine":
                        // Combine(string[]) -- the params-array overload (a
                        // single SZARRAY param): the runtime icall folds every
                        // element left-to-right through the 2-arg semantics.
                        if (ps.Length == 1 && ps[0] == 0x1D)
                            return I("il2cpp::runtime::icall_path_combine_many", 1, true, true, false,
                                returnTypeName: "System.String");
                        if (ps.Length == 2) return I("il2cpp::runtime::icall_path_combine", 2, true, true, false);
                        // Work order #24 + nb2: Combine(string,string,string[,string])
                        // is the params-array form -- the IL pushes all args in
                        // one call, but the runtime icall takes exactly
                        // (string, string) (il2cpp_io.h has no multi-arg
                        // combine). The resolver emits the NestedCombineMarker
                        // and StackFold expands the N-ary call into nested
                        // icall_path_combine(combine(a,b),c) calls (StackFold.cs
                        // NestedCombineMarker handling -- 3-arg folded since
                        // Work order #24, extended to 4-arg in nb2).
                        if (ps.Length >= 3)
                            return new ResolvedMethod(ResolvedMethod.NestedCombineMarker, ps.Length, false, true, true,
                                new bool[ps.Length], false, ReturnTypeName: "System.String");
                        // net48 has exactly Combine(string,string),
                        // (string,string,string), (string,string,string,string) and
                        // the params-array form -- any other arity is not a
                        // net48 overload (whitelist category 4).
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): Path.Combine with {ps.Length} " +
                            "arg(s) -- net48 has only the 2/3/4-arg and params-array forms " +
                            "[Reference Source path.cs:1197,1207,1218,1230]");
                    case "GetFileName": return I("il2cpp::runtime::icall_path_get_file_name", 1, true, true, false);
                    case "GetExtension": return I("il2cpp::runtime::icall_path_get_extension", 1, true, true, false);
                    case "ChangeExtension": return I("il2cpp::runtime::icall_path_change_extension", 2, true, true, false);
                    // nb2 IO-PATH2: the pathproc.h extension icalls had
                    // runtime implementations but NO mapping arms -- real calls
                    // resolved to phantom generated-name symbols (silent fold
                    // fall-through -> C++ compile error, nb2 red probe). All
                    // return the managed path string.
                    case "GetTempPath": return I("il2cpp::runtime::il2cpp_path_get_temp_path", 0, true, true, false,
                        returnTypeName: "System.String");
                    case "GetFullPath": return I("il2cpp::runtime::il2cpp_path_get_full_path", 1, true, true, false,
                        returnTypeName: "System.String");
                    case "HasExtension": return I("il2cpp::runtime::il2cpp_path_has_extension", 1, true, false, false);
                    // nb2 IO-PATH2: NET-NEW runtime extensions (pathproc.h /
                    // pathproc.cpp) -- pure string splitting, net48
                    // edge cases pinned in p-nb2-iopath.
                    case "GetDirectoryName": return I("il2cpp::runtime::il2cpp_path_get_directory_name", 1, true, true, false,
                        returnTypeName: "System.String");
                    case "GetFileNameWithoutExtension": return I("il2cpp::runtime::il2cpp_path_get_file_name_without_extension", 1, true, true, false,
                        returnTypeName: "System.String");
                    // 轮 112：Path 扩展面 6 条。GetInvalidFileNameChars /
                    // GetInvalidPathChars 返回 FRESH char[]（每次调用新数组）。
                    case "GetInvalidFileNameChars":
                        if (ps.Length == 0)
                            return I("il2cpp::runtime::icall_path_get_invalid_file_name_chars", 0, true, true, false,
                                returnTypeName: "System.Char[]");
                        return null;
                    case "GetInvalidPathChars":
                        if (ps.Length == 0)
                            return I("il2cpp::runtime::icall_path_get_invalid_path_chars", 0, true, true, false,
                                returnTypeName: "System.Char[]");
                        return null;
                    // GetPathRoot：null 输入 → null；空串 → ArgumentException。
                    case "GetPathRoot":
                        if (ps.Length == 1 && ps[0] == 0x0E)
                            return I("il2cpp::runtime::icall_path_get_path_root", 1, true, true, false,
                                returnTypeName: "System.String");
                        return null;
                    // IsPathRooted：null / 空串 → false（net48）。
                    case "IsPathRooted":
                        if (ps.Length == 1 && ps[0] == 0x0E)
                            return I("il2cpp::runtime::icall_path_is_path_rooted", 1, true, false, false);
                        return null;
                    // GetRandomFileName：12 字符随机名（无参数）。
                    case "GetRandomFileName":
                        if (ps.Length == 0)
                            return I("il2cpp::runtime::icall_path_get_random_file_name", 0, true, true, false,
                                returnTypeName: "System.String");
                        return null;
                    // GetTempFileName：创建 0 字节临时文件并返回全路径。
                    case "GetTempFileName":
                        if (ps.Length == 0)
                            return I("il2cpp::runtime::icall_path_get_temp_file_name", 0, true, true, false,
                                returnTypeName: "System.String");
                        return null;
                    default: return null;
                }
            case "System.IO.FileInfo":
                switch (name)
                {
                    case ".ctor":
                        // FileInfo(string) -- object icall: stores the path in the
                        // GC-ref slot (receiver-first call shape, like StringIO).
                        if (count == 1 && ps[0] == 0x0E)
                            return I("il2cpp::runtime::icall_fileinfo_ctor", 1, false, false, true);
                        // net48 has exactly FileInfo(string) -- any other arity
                        // is not a net48 overload (whitelist category 4).
                        throw new NotSupportedException(
                            $"LOUD whitelist (net48 has no such overload): FileInfo ctor with {count} " +
                            "param(s) -- net48 has only (string) [Reference Source fileinfo.cs:69]");
                    case "get_Length":
                        // FileInfo.Length (instance long): stat the stored path at
                        // call time; 0 when it cannot be stat'ed (M3 result
                        // conventions, see il2cpp_io.h).
                        return I("il2cpp::runtime::icall_fileinfo_get_length", 0, true, false, true, null, "l");
                    default: throw new NotSupportedException(
                        $"LOUD whitelist (batch 167 sync-completion model has no FileInfo surface): " +
                        $"System.IO.FileInfo.{name} -- " +
                        "non-model-expressable owner, reject at transpile time [Reference Source mscorlib/system/io/fileinfo.cs]");
                }
            default: return null;
        }
    }
}
