#pragma once
// stubs.h -- Internal CLR helper stub declarations (see stubs.cpp).
// Self-contained: pulls the API types via a header-relative path (resolves
// from ANY including TU -- generated code lives outside src/runtime).

#include "../il2cpp_api.h"
#include "il2cpp_time.h"
// p0c domains: the generated code sees these declarations through stubs.h
// (the include table in CodeGenerator is another seat's file). il2cpp_rwlock.h
// and il2cpp_remoting.h also carry the class descriptors the generated
// newobj/base-class/isinst references need; com_factory.h carries the
// ObjectCreationDelegate descriptor.
#include "il2cpp_rwlock.h"
#include "il2cpp_remoting.h"
#include "com_factory.h"
// p0c D2/D3: the Debugger icalls (debuggerext.h) were mapped but never
// visible to generated code -- no e2e case had ever called IsAttached /
// IsLogging. The real OS queries live there now.
#include "debuggerext.h"

#include <cstdint>

#include "serialization.h"     // 轮 130: the BCL serialization carriers

namespace il2cpp {
namespace runtime {

int32_t icall_array_get_cor_element_type_of_element_type(Il2CppObject* arr);
Il2CppObject* icall_gc_allocate_new_array(int32_t length, int32_t elementType);
int32_t icall_com_aware_weak_reference_has_interop_info(Il2CppObject* self);
void icall_exception_save_stack_traces_from_deep_copy(Il2CppObject* self);
int32_t icall_exception_get_exception_count();
// ilistException: System.Exception message carrier. BCL exception ctors are
// otherwise no-ops, so `new Exception("a")` would lose its message and
// get_Message could never answer it. The ctor icall captures {object ->
// message}; the get icall reads it back (miss/null -> the empty string;
// the catch-variable carrier path is untouched).
void icall_exception_ctor_message(Il2CppObject* self, Il2CppString* message);
Il2CppString* icall_exception_get_message(Il2CppObject* obj);
// The catch CARRIER: a real exception OBJECT for an exception that crossed a
// method boundary. The type name and message are the ones the DotNetException
// carried; 'chain' is its throw-time type chain, which supplies the descriptor's
// base (il2cpp_exception_class_by_name). Before this existed the carrier was the
// type name interned as a managed STRING, so handing it to a method typed
// System.Exception made GetType() answer "System.String" -- the exception's
// identity was gone. Returns a zero-arg exception instance whose klass names the
// thrown type and whose side-table entry carries the message.
Il2CppObject* il2cpp_exception_carrier_new(const char* chain, const char* message);

// console134: the carrier with an EXPLICIT HResult (0 = use the thrown type's
// default). A failing OS call reports its own code (Console device ->
// 0x80070006), which net48 keeps in the exception instance's _HResult.
Il2CppObject* il2cpp_exception_carrier_new_hresult(const char* chain, const char* message,
                                                   int32_t hresult);
// nb1 EXC-CHAIN: the 2-arg System.Exception::.ctor(string, Exception)
// captures BOTH the message and the INNER EXCEPTION OBJECT into the side
// table (the 1-arg ctor above routes here with a null inner). get_Inner
// Exception reads the inner back (null when the entry has none);
// get_base_exception walks the inner chain to its ROOT and returns the
// receiver ITSELF when there is no inner (net48 GetBaseException
// semantics).
void icall_exception_ctor_message_inner(Il2CppObject* self, Il2CppString* message, Il2CppObject* inner);
Il2CppObject* icall_exception_get_inner_exception(Il2CppObject* obj);
Il2CppObject* icall_exception_get_base_exception(Il2CppObject* obj);
// excmsg: the Argument*Exception ctor with net48 Message/ParamName semantics.
// kind: 0 ArgumentException / 1 ArgumentNullException /
//       2 ArgumentOutOfRangeException. hasText: the ctor shape HAS a message
// parameter (a null message then yields the generic reflection text; without
// one the type's default resource text is used). 'actual' is the
// ArgumentOutOfRangeException ActualValue box (null for every other shape).
void icall_exception_ctor_arg(Il2CppObject* self, Il2CppString* message, Il2CppString* paramName,
                              Il2CppObject* inner, Il2CppObject* actual, int32_t kind, int32_t hasText);
// 轮 205: System.Globalization.CultureNotFoundException 的五个 ctor 形状
// (paramName,name) / (message,id,inner) / (message,id,message) /
// (message,name,inner)。三者共用同一侧表槽位 (self, message, paramName,
// inner)；文化标识符（名称或 LCID）在本模型的实例上无字段，按已声明偏离丢弃。
// net48 该类型的默认 _HResult 即 COR_E_ARGUMENT（ArgumentException 族），
// 与本函数写入的值一致。
void icall_exception_ctor_culture_not_found(Il2CppObject* self, Il2CppString* message,
                                            Il2CppString* paramName, Il2CppObject* inner);
// 轮 206: the (string message, string second[, Exception inner]) ctor family
// (FileNotFoundException/FileLoadException/BadImageFormatException/MissingField|
// MissingMember|MissingMethod/ObjectDisposed/DuplicateWaitObject/Cryptographic|
// CryptographicUnexpectedOperation/MissingSatelliteAssembly). The second name
// has no field on this runtime's instance -- a DECLARED deviation; Message +
// InnerException are stored and the type's default _HResult is looked up from
// 'typeName' (the owner-name literal the resolver appends).
void icall_exception_ctor_second_arg(Il2CppObject* self, Il2CppString* message,
                                     Il2CppString* second, Il2CppObject* inner,
                                     const char* typeName);
// 轮 207: the HResult ctor family -- (string message, int errorCode) and
// (int errorCode[, string resId]). Message stored verbatim; a NON-ZERO code
// overrides the instance _HResult (a zero code keeps the type default). The
// trailing resId string has no field here (declared deviation).
void icall_exception_ctor_hresult(Il2CppObject* self, Il2CppString* message,
                                  int32_t errorCode, const char* typeName);
// excmsg: get_ParamName on a CONSTRUCTED exception -- the INSTANCE value the
// ctor stored (null when the ctor shape carried no parameter name); a receiver
// without a side-table entry falls back to the throw snapshot.
Il2CppString* icall_exception_get_param_name(Il2CppObject* obj);
// excapi1: Exception.HResult on a CONSTRUCTED exception -- the net48 default
// _HResult captured by the ctor (ArgumentException family -> COR_E_ARGUMENT
// 0x80070057, the base -> COR_E_EXCEPTION 0x80131500). A receiver with no
// side-table entry falls back to COR_E_EXCEPTION.
int32_t icall_exception_get_hresult(Il2CppObject* obj);
// excapi1: Exception.Data -- the per-exception key/value store as a managed
// IDictionary (a Hashtable object, created lazily and cached per exception so
// the SAME object is returned on every access). Null receiver -> NRE.
Il2CppObject* icall_exception_get_data(Il2CppObject* obj);
// excapi1: Exception.ToString() -- net48 renders "<TypeName>: <Message>" (the
// composed message; the type-based default text for a parameterless ctor).
Il2CppString* icall_exception_to_string(Il2CppObject* obj);
// excmsg: `throw new Argument*Exception(...)` -- composes the net48 message
// text (the SAME composition the constructed-instance icall uses) and throws a
// carrier with the ctor's ParamName recorded for the catch variable.
//   typeName: the exception type chain the carrier reports
//   kind    : 0 ArgumentException / 1 ArgumentNullException / 2 AOOR
//   hasText : the ctor shape HAS a message parameter (null -> generic text)
[[noreturn]] void il2cpp_throw_exception_ctor(const char* typeName, int32_t kind,
                                              Il2CppString* message, Il2CppString* paramName,
                                              Il2CppObject* actual, int32_t hasText);
// nb1 EXC-CHAIN: the constant-null arms for the property surface that has
// no constructed state in the carrier (get_TargetSite / get_StackTrace on a
// never-thrown constructed exception -- net48 returns null; oracle pins all
// null). get_Source / get_HelpLink moved OFF this arm in 轮 129: a constructed
// exception defaults to String.Empty and set_Source / set_HelpLink store the
// instance value (see below).
Il2CppObject* icall_exception_get_null_ref(Il2CppObject* self);
// 轮 129: Exception.Source / HelpLink -- the INSTANCE strings. A constructed
// exception defaults to String.Empty; the setter stores (null stores null),
// creating the side-table entry when the instance has none.
Il2CppObject* icall_exception_get_source(Il2CppObject* self);
Il2CppObject* icall_exception_get_help_link(Il2CppObject* self);
void icall_exception_set_source(Il2CppObject* self, Il2CppString* value);
void icall_exception_set_help_link(Il2CppObject* self, Il2CppString* value);
#include "serialization.h"     // 轮 130: the BCL serialization carriers

// 轮 130: Exception.GetObjectData(SerializationInfo, StreamingContext) -- a
// no-op (DOCUMENTED DEVIATION). net48 writes 12 serialization entries
// (ClassName/Message/Data/InnerException/HelpURL/StackTraceString/...); this
// runtime has no serialization stack, so the write would have nowhere to go.
// The observable contract preserved: a valid call does not throw; a null
// receiver throws NullReferenceException.
void icall_exception_get_object_data(Il2CppObject* self, Il2CppObject* info,
                                     System_Runtime_Serialization_StreamingContext context);
Il2CppObject* icall_type_get_type_from_handle_unsafe(intptr_t handle);
int64_t icall_jit_info_get_compiled_il_bytes();
int64_t icall_jit_info_get_compiled_method_count();
Il2CppObject* icall_assembly_load_context_get_loaded_assemblies();
int32_t icall_assembly_load_context_is_tracing_enabled();
// System.Diagnostics.StackTrace.GetStackFramesInternal (net48 ABI:
// static void (StackFrameHelper, int, bool, Exception)). The mscorlib-internal
// frame enumerator -- unreachable from user code and unused by the transpiled
// StackTrace surface (il2cpp_stacktrace.h captures the shadow frame stack).
// Kept as a deterministic no-op so nothing dangles.
void icall_stack_trace_get_stack_frames_internal(Il2CppObject* sfh, int32_t skipFrames, int32_t fNeedFileInfo, Il2CppObject* e);

// Number formatting stubs
Il2CppObject* icall_number_format_decimal(Il2CppObject* str, int32_t digits);
Il2CppObject* icall_number_format_double(double value, Il2CppString* fmt, Il2CppObject* provider);
Il2CppObject* icall_number_format_int32(int32_t value, Il2CppString* fmt, Il2CppObject* provider);
Il2CppObject* icall_number_format_uint32(uint32_t value, Il2CppString* fmt, Il2CppObject* provider);
Il2CppObject* icall_number_format_int64(int64_t value, Il2CppString* fmt, Il2CppObject* provider);
Il2CppObject* icall_number_format_uint64(uint64_t value, Il2CppString* fmt, Il2CppObject* provider);
Il2CppObject* icall_number_format_single(float value, Il2CppString* fmt, Il2CppObject* provider);
void icall_number_number_buffer_to_decimal(Il2CppObject* str, Il2CppObject* decimal);
double icall_number_number_buffer_to_double(Il2CppObject* str);
Il2CppObject* icall_number_format_number_buffer(int32_t options, int32_t numBase);

// ParseNumbers stubs
int64_t icall_parse_numbers_string_to_long(Il2CppString* str, int32_t radix, int32_t flags);
int32_t icall_parse_numbers_string_to_int(Il2CppString* str, int32_t radix, int32_t flags);
Il2CppObject* icall_parse_numbers_int_to_string(int32_t value, int32_t radix, int32_t flags);
Il2CppObject* icall_parse_numbers_long_to_string(int64_t value, int32_t radix, int32_t flags);

// CurrentSystemTimeZone stubs
int32_t icall_current_system_timezone_native_get_time_zone_minute_offset();
Il2CppObject* icall_current_system_timezone_native_get_daylight_name();
Il2CppObject* icall_current_system_timezone_native_get_standard_name();
Il2CppObject* icall_current_system_timezone_native_get_daylight_changes(int32_t year);

// CultureData stubs
int32_t icall_culture_data_lcid_to_locale_name(int32_t lcid);
int32_t icall_culture_data_locale_name_to_lcid(Il2CppString* name);
void icall_culture_data_native_init_culture_data(Il2CppObject* self);
Il2CppObject* icall_culture_data_native_get_number_format_info_values(Il2CppObject* self);

// CodeAccessSecurityEngine stubs
void icall_code_access_security_engine_special_demand(int32_t flag);
int32_t icall_code_access_security_engine_quick_check_for_all_demands();
int32_t icall_code_access_security_engine_all_domains_homogeneous_with_no_stack_modifiers();
int32_t icall_code_access_security_engine_check_n_return_so(int32_t flag);

// CompressedStack stubs
Il2CppObject* icall_compressed_stack_get_delayed_compressed_stack(Il2CppObject* self);
void icall_compressed_stack_destroy_delayed_compressed_stack(Il2CppObject* self);
void icall_compressed_stack_destroy_dcs_list(Il2CppObject* self);
int32_t icall_compressed_stack_get_dcs_count(Il2CppObject* self);

// DomainCompressedStack stubs
int32_t icall_domain_compressed_stack_create_domain_compressed_stack(Il2CppObject* self);
int32_t icall_domain_compressed_stack_get_domain_compressed_stack_size(Il2CppObject* self);
int32_t icall_domain_compressed_stack_get_domain_compressed_stack_flags(Il2CppObject* self);
Il2CppObject* icall_domain_compressed_stack_get_domain_compressed_stack_stack_blobs(Il2CppObject* self);

// ThreadPool counting icalls -- net48-aligned (GN-20). min worker = min IO =
// ProcessorCount; max worker = 32767 (64-bit) / 1023 (32-bit); max IO = 1000
// (see stubs.cpp -- the tpcountcase net48 probe pinned these). ThreadCount
// reports the live fixed-pool worker count (net48 has no such member).
int32_t icall_thread_pool_get_thread_count();
int32_t icall_thread_pool_get_min_threads();
int32_t icall_thread_pool_get_max_threads();
// net6/net7: CanSetMin/MaxIOCompletionThreads -- constant false (no IOCP model).
bool icall_thread_pool_can_set_io_threads();
int32_t icall_thread_pool_get_available_threads();
// The PUBLIC out-param forms (net48-aligned):
//   GetMinThreads    -> (ProcessorCount, ProcessorCount)
//   GetMaxThreads    -> (maxWorker, 1000)
//   GetAvailableThreads -> (maxWorker, 1000)  [quiescent == max]
void icall_thread_pool_get_min_threads_out(int32_t* workerThreads, int32_t* completionPortThreads);
void icall_thread_pool_get_max_threads_out(int32_t* workerThreads, int32_t* completionPortThreads);
void icall_thread_pool_get_available_threads_out(int32_t* workerThreads, int32_t* completionPortThreads);

// OverlappedData stubs
int32_t icall_overlapped_data_get_pending_count(Il2CppObject* self);
int32_t icall_overlapped_data_get_wait_handle(Il2CppObject* self);
int32_t icall_overlapped_data_get_error_code(Il2CppObject* self);

// Crypto/X509 stubs
Il2CppObject* icall_crypto_utils_create_csp(Il2CppObject* self);
Il2CppObject* icall_crypto_utils_decrypt_data(Il2CppObject* self, Il2CppObject* data);
Il2CppObject* icall_crypto_utils_encrypt_data(Il2CppObject* self, Il2CppObject* data);
Il2CppObject* icall_crypto_utils_export_key(Il2CppObject* self, Il2CppObject* password);
Il2CppObject* icall_crypto_utils_generate_key(int32_t keySize);
int32_t icall_crypto_utils_get_enforce_fips_policy_setting();
Il2CppObject* icall_crypto_utils_get_key_parameter(Il2CppObject* self, Il2CppString* name);
Il2CppObject* icall_crypto_utils_get_key_set_security_info(Il2CppObject* self);
Il2CppObject* icall_crypto_utils_get_provider_parameter(Il2CppObject* self, Il2CppString* name);
Il2CppObject* icall_crypto_utils_get_user_key(Il2CppObject* self);
Il2CppObject* icall_crypto_utils_import_bulk_key(Il2CppObject* self, Il2CppObject* data);
Il2CppObject* icall_crypto_utils_import_csp_blob(Il2CppObject* self, Il2CppObject* data);
Il2CppObject* icall_crypto_utils_import_key(Il2CppObject* self, Il2CppObject* data);
int32_t icall_crypto_utils_produce_legacy_hmac_values();
Il2CppObject* icall_crypto_utils_open_csp(Il2CppObject* self, int32_t flags);
Il2CppObject* icall_crypto_utils_acquire_csp(Il2CppObject* self);
Il2CppObject* icall_x509_utils_add_certificate_to_store(Il2CppObject* self, Il2CppObject* cert);
Il2CppObject* icall_x509_utils_export_certificates_to_blob(Il2CppObject* self, Il2CppObject* password);
Il2CppObject* icall_x509_utils_get_cert_raw_data(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_date_not_after(Il2CppObject* self);

// AppDomain stubs
Il2CppObject* icall_appdomain_is_unloading_forced_finalize();
int32_t icall_appdomain_is_finalizing_for_unload();
Il2CppObject* icall_appdomain_publish_anonymously_hosted_dynamic_methods_assembly();
int32_t icall_appdomain_is_domain_id_valid(int32_t id);
Il2CppObject* icall_appdomain_get_default_domain();
Il2CppObject* icall_appdomain_get_fusion_context();
Il2CppObject* icall_appdomain_get_security_descriptor();
int32_t icall_appdomain_n_create_domain(Il2CppString* name, Il2CppObject* info, Il2CppObject* evidence);
Il2CppObject* icall_appdomain_n_create_instance(int32_t id, Il2CppString* typeName);
void icall_appdomain_update_loader_optimization(int32_t optimization);
Il2CppObject* icall_appdomain_is_string_interned(Il2CppString* str);
Il2CppObject* icall_appdomain_get_or_intern_string(Il2CppString* str);
void icall_appdomain_n_unload(int32_t id);
int32_t icall_appdomain_get_id();

// AppDomain manager / fusion PNSE stubs (net48 QCalls): the simplified
// runtime has no AppDomain manager model and no fusion update pipeline --
// the documented PNSE contract.
void icall_appdomain_disable_fusion_updates_from_ad_manager(int32_t domainId);
void icall_appdomain_get_app_domain_manager_type(int32_t domainId, Il2CppString** assemblyName, Il2CppString** typeName);
void icall_appdomain_set_app_domain_manager_type(int32_t domainId, Il2CppString* assemblyName, Il2CppString* typeName);
void icall_appdomain_set_canonical_conditional_aptca_list(int32_t domainId, Il2CppString* list);

//------------------------------------------------------------------------------
// Full-framework audit-gap closure (2026-08-22) -- see stubs.cpp for the
// per-entry contracts.
//------------------------------------------------------------------------------
void icall_gc_get_memory_info_5(uint32_t* highWaterMark, int64_t* totalAvailable,
                                uint32_t* lastGcTime, uintptr_t* pauseTime0,
                                uintptr_t* pauseTime1);
void icall_gc_get_memory_info_6(uint64_t* highWaterMark, uint64_t* totalAvailable,
                                uint64_t* lastGcTime, uint32_t* pauseTime0,
                                uintptr_t* pauseTime1, uintptr_t* pauseTime2);
void icall_number_double_to_number(double value, int32_t decimals, void* buffer);
double icall_number_number_to_double(void* buffer);
void icall_rh_bulk_move_with_write_barrier(void* dst, void* src, int64_t size);
Il2CppObject* icall_thread_get_deserialization_tracker(Il2CppObject* context);
void icall_tracing_status_changed_ctor(Il2CppObject* self);
int32_t icall_tracing_status_changed_get_enabled(Il2CppObject* self);
int32_t icall_tracing_status_changed_get_trace_level(Il2CppObject* self);
int32_t icall_interlocked_compare_exchange_found(int32_t* location, int32_t value,
                                                 int32_t comparand, int32_t* found);
void icall_weak_reference_finalize(Il2CppObject* self);
Il2CppObject* icall_appdomain_n_create_context();
void icall_environment_get_version_ex();

// Remaining X509 stubs
Il2CppObject* icall_x509_utils_get_date_not_before(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_issuer_name(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_public_key_oid(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_public_key_parameters(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_public_key_value(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_subject_info(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_serial_number(Il2CppObject* self);
Il2CppObject* icall_x509_utils_get_thumbprint(Il2CppObject* self);
int32_t icall_x509_utils_query_cert_blob_type(Il2CppObject* self);
int32_t icall_x509_utils_query_cert_file_type(Il2CppString* path);

// Remaining Environment stubs
Il2CppObject* icall_environment_get_environment_variable_native(Il2CppString* name);
// (icall_environment_get_version/_ex declared above -- PNSE contract)

// Remaining DateTime stubs
int64_t icall_datetime_get_system_time_as_file_time();
int32_t icall_datetime_validate_system_time(int64_t ticks);
int64_t icall_datetime_get_system_time_with_leap_seconds_handling();
int64_t icall_datetime_system_file_time_to_system_time(int64_t ticks);
int64_t icall_datetime_system_time_to_system_file_time(int64_t ticks);

// Remaining String stubs
int32_t icall_string_native_compare_ordinal_ex(Il2CppObject* str1, Il2CppObject* str2, int32_t offset1, int32_t count1, int32_t offset2, int32_t count2);
int32_t icall_string_native_compare_ordinal_ignore_case_wc(Il2CppString* str, Il2CppString* value);
Il2CppObject* icall_string_internal_marvin32_hash_string(Il2CppString* str);

// Remaining Environment stubs
void icall_environment_fail_fast(Il2CppObject* message);

// Remaining miscellaneous stubs
Il2CppObject* icall_object_memberwise_clone(Il2CppObject* self);
Il2CppObject* icall_array_get_data_ptr_offset_internal(Il2CppObject* arr);
Il2CppObject* icall_string_is_fast_sort(Il2CppString* str);
int32_t icall_string_is_ascii(Il2CppString* str);
void icall_string_set_trail_byte(Il2CppObject* self, uint8_t value);
bool icall_string_try_get_trail_byte(Il2CppObject* self, uint8_t* result);
int32_t icall_delegate_internal_equal_types(Il2CppObject* d1, Il2CppObject* d2);
int32_t icall_delegate_compare_unmanaged_function_ptrs(Il2CppObject* d1, Il2CppObject* d2);
void icall_buffer_internal_block_copy(Il2CppObject* src, int32_t srcOffset, Il2CppObject* dst, int32_t dstOffset, int32_t count);
Il2CppObject* icall_base_config_handler_run_parser();
int32_t icall_decimal_fcall_to_int32(Il2CppObject* d);
int32_t icall_default_binder_can_convert_primitive_object_to_type(Il2CppObject* obj, int32_t targetType);
Il2CppObject* icall_enum_internal_get_underlying_type(Il2CppClass* enumType);
Il2CppObject* icall_app_domain_setup_update_context_property(Il2CppObject* self, Il2CppString* name, Il2CppObject* value);
Il2CppObject* icall_marshal_by_ref_object_get_com_i_unknown(Il2CppObject* self);
Il2CppObject* icall_missing_member_exception_format_signature(Il2CppString* str);
int32_t icall_type_op_inequality(Il2CppObject* t1, Il2CppObject* t2);
int32_t icall_value_type_get_hash_code_of_ptr(void* ptr);
int32_t icall_clr_config_check_legacy_managed_deflate_stream();
int32_t icall_clr_config_check_throw_unobserved_task_exceptions();
int32_t icall_security_context_get_impersonation_flow_mode();
int32_t icall_security_context_is_default_thread_security_info();
void icall_security_manager_set_thread_security(int32_t flag);
Il2CppObject* icall_security_runtime_get_security_object_for_frame();
// GN-20 (audit-internalcalls mscorlib final realGap, row 492): the net48 ABI
// is int32 OpenThreadToken(TokenAccessLevels dwDesiredAccess, WinSecurityContext
// OpenAs, out SafeAccessTokenHandle& phThreadToken). The out SafeAccessTokenHandle
// object cannot be constructed in ILC (safehandle.h), so this is a W7 stub that
// returns 0 (failure) and leaves the out slot untouched -- see identity.h for the
// PUBLIC WindowsIdentity surface that substitutes the managed chain.
int32_t icall_security_principal_win32_open_thread_token(int32_t dwDesiredAccess, int32_t openAs, Il2CppObject** phThreadToken);
int32_t icall_globalization_calendar_data_native_get_two_digit_year_max(int32_t calendarId);
Il2CppObject* icall_globalization_calendar_data_native_get_calendars(int32_t calendarId);
Il2CppObject* icall_globalization_culture_info_native_get_locale_info_ex(int32_t lcid);

// Remaining Thread/Interlocked stubs
void icall_synchronization_context_wait_helper(int32_t millisecondsTimeout);
int32_t icall_compressed_stack_is_immediate_completion_candidate();
Il2CppObject* icall_compressed_stack_get_domain_compressed_stack();
Il2CppObject* icall_compressed_stack_get_homogeneous_pls();
int32_t icall_domain_compressed_stack_get_desc_count();
Il2CppObject* icall_domain_compressed_stack_get_domain_permission_sets();
Il2CppObject* icall_domain_compressed_stack_get_descriptor_info();
int32_t icall_domain_compressed_stack_ignore_domain(int32_t id);
void icall_host_execution_context_manager_release_host_security_context();
Il2CppObject* icall_host_execution_context_manager_clone_host_security_context();
Il2CppObject* icall_overlapped_data_free_native_overlapped();
Il2CppObject* icall_overlapped_data_get_overlapped_from_native();
int32_t icall_overlapped_data_check_vm_for_io_packet();
void icall_thread_pool_notify_work_item_complete();
void icall_thread_pool_report_thread_status(int32_t status);
void icall_thread_pool_notify_work_item_progress_native();
int32_t icall_thread_pool_is_thread_pool_hosted();
void icall_thread_pool_clear_notify();
void icall_threadobj_spin_wait(int32_t iterations);
// net9/10 E2E campaign (environment sweep): 64-bit probes (stubs.cpp).
int32_t icall_environment_get_is_64bit_process();
int32_t icall_environment_get_is_64bit_operating_system();

// Remaining Environment/Calendar/CultureInfo/EncodingTable/Diagnostics stubs
int32_t icall_environment_get_resource_from_default(Il2CppString* name, Il2CppString* value);
int32_t icall_environment_get_compatibility_flag(Il2CppString* flag);
int32_t icall_calendar_data_native_get_two_digit_year_max(int32_t calendarId);
int32_t icall_calendar_data_native_get_calendars(int32_t calendarId, int32_t* calendars);
int32_t icall_culture_info_native_get_locale_info_ex_int(int32_t lcid);
void icall_culture_info_native_set_thread_locale(int32_t lcid);
Il2CppObject* icall_encoding_table_native_create_open_file_mapping();
void icall_assert_show_default_assert_dialog();
void icall_log_add_log_switch(Il2CppString* name, int32_t level);
void icall_log_modify_log_switch(Il2CppString* name, int32_t level);
void icall_assembly_loadmodule_unsupported();
void icall_assembly_get_version_unsupported();
void icall_win32_set_thread_token_unsupported(int32_t token);

// Security domain stubs (r126 Security residual - missing icall declarations)
void System_Reflection_SecurityContextFrame_Push_6486941fdb5c9d56(Il2CppObject* arg0);
void System_Reflection_SecurityContextFrame_Pop_0e14d38423f93423();
void System_Runtime_CompilerServices_RuntimeHelpers_ProbeForSufficientStack_822160b172e6de22();
void System_Guid_NewGuid_03c02fe8f2eb79a9(Il2CppDateTime* ret);
void System_Runtime_InteropServices_Marshal_CopyToManaged_462fd10303ea5155(Il2CppObject* arg0, int32_t arg1, Il2CppObject* arg2, Il2CppObject* arg3);

// Security P/Invoke stubs (declared in windows.h but not visible across TUs)
extern "C" int32_t ConvertSecurityDescriptorToStringSecurityDescriptorW(int32_t, int32_t, int32_t, int32_t, int32_t);
extern "C" int32_t GetNamedSecurityInfoW(const char16_t*, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
extern "C" int32_t GetSecurityInfo(int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
extern "C" int32_t SetNamedSecurityInfoW(const char16_t*, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);
extern "C" int32_t SetSecurityInfo(int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t, int32_t);

} // namespace runtime
} // namespace il2cpp
