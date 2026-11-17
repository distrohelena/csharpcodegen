#pragma once

#include <type_traits>
#include "native_algorithm.hpp"
#include "native_owned_ptr.hpp"
#include "native_managed_string.hpp"

// The generated configuration is optional for direct hosted consumers.  When it
// is present, its capability values remain the single source of truth.
#if defined(__has_include)
#if __has_include("helcpp_config.hpp")
#include "helcpp_config.hpp"
#endif
#endif

#ifndef HE_CPP_USE_STD_STRING
#define HE_CPP_USE_STD_STRING 1
#endif

#ifndef HE_CPP_USE_STD_VECTOR
#define HE_CPP_USE_STD_VECTOR 1
#endif

#ifndef HE_CPP_USE_STD_UNORDERED_MAP
#define HE_CPP_USE_STD_UNORDERED_MAP 1
#endif

#ifndef HE_CPP_USE_STD_UNORDERED_SET
#define HE_CPP_USE_STD_UNORDERED_SET 1
#endif

#ifndef HE_CPP_USE_EXCEPTIONS
#define HE_CPP_USE_EXCEPTIONS 1
#endif

#ifndef HE_CPP_USE_RTTI
#define HE_CPP_USE_RTTI 1
#endif

#ifndef HE_CPP_USE_STD_FUNCTION
#define HE_CPP_USE_STD_FUNCTION 1
#endif

#ifndef HE_CPP_USE_STD_CHRONO
#define HE_CPP_USE_STD_CHRONO 1
#endif

#ifndef HE_CPP_USE_STD_SHARED_PTR
#define HE_CPP_USE_STD_SHARED_PTR 1
#endif

#ifndef HE_CPP_RUNTIME_HAS_HOSTED_SERVICES
#define HE_CPP_RUNTIME_HAS_HOSTED_SERVICES 1
#endif

#if !HE_CPP_USE_STD_STRING || !HE_CPP_USE_STD_VECTOR || !HE_CPP_USE_STD_UNORDERED_MAP || !HE_CPP_USE_STD_UNORDERED_SET || !HE_CPP_USE_STD_FUNCTION || !HE_CPP_USE_STD_CHRONO || !HE_CPP_USE_STD_SHARED_PTR
#if !defined(HE_CPP_RUNTIME_PROVIDER_HEADER)
#error "A custom runtime provider is required when standard string, vector, unordered-map, or unordered-set storage is disabled. Define HE_CPP_RUNTIME_PROVIDER_HEADER to a header that declares he_cpp_custom::String, Vector<T>, UnorderedMap<K,V,H,E>, UnorderedSet<T,H,E>, Hash<T>, and Fail(const char*)."
#endif
#endif

#if defined(HE_CPP_RUNTIME_PROVIDER_HEADER)
#include HE_CPP_RUNTIME_PROVIDER_HEADER
#endif

#if HE_CPP_USE_STD_STRING
#include <string>
#endif

#if HE_CPP_USE_STD_VECTOR
#include <vector>
#endif

#if HE_CPP_USE_STD_UNORDERED_MAP
#include <unordered_map>
#endif

#if HE_CPP_USE_STD_UNORDERED_SET
#include <unordered_set>
#endif

#if HE_CPP_USE_STD_FUNCTION || HE_CPP_USE_STD_STRING
#include <functional>
#endif

#if HE_CPP_USE_STD_SHARED_PTR
#include <memory>
#endif

#if defined(HE_CPP_RUNTIME_PROVIDER_HEADER) && (!HE_CPP_USE_STD_UNORDERED_MAP || !HE_CPP_USE_STD_UNORDERED_SET || !HE_CPP_USE_STD_STRING)
#define HE_CPP_RUNTIME_USE_CUSTOM_HASH 1
#else
#define HE_CPP_RUNTIME_USE_CUSTOM_HASH 0
#endif

#if !defined(HE_CPP_RUNTIME_PROVIDER_HEADER)
#if defined(__has_include)
#if __has_include(<cstdlib>)
#include <cstdlib>
#define HE_CPP_RUNTIME_HAS_STD_ABORT 1
#endif
#endif
#endif

#ifndef HE_CPP_RUNTIME_HAS_STD_ABORT
#define HE_CPP_RUNTIME_HAS_STD_ABORT 0
#endif

#if HE_CPP_USE_STD_STRING
using HeCppRawString = std::string;
#else
using HeCppRawString = he_cpp_custom::String;
#endif

/// <summary>Represents managed strings with independent null state over the selected native byte storage.</summary>
using HeCppString = HeCppManagedString<HeCppRawString>;

/// <summary>Selects the consumer's callable storage when standard delegates are unavailable.</summary>
#if HE_CPP_USE_STD_FUNCTION
template <typename TSignature>
using HeCppFunction = std::function<TSignature>;
#else
template <typename TSignature>
using HeCppFunction = he_cpp_custom::Function<TSignature>;
#endif

#if HE_CPP_USE_STD_SHARED_PTR
template <typename TValue> using HeCppSharedPtr = std::shared_ptr<TValue>;
#else
template <typename TValue> using HeCppSharedPtr = he_cpp_custom::SharedPtr<TValue>;
#endif

#if HE_CPP_USE_STD_VECTOR
template <typename TValue>
using HeCppVector = std::vector<TValue>;
#else
template <typename TValue>
using HeCppVector = he_cpp_custom::Vector<TValue>;
#endif

#if HE_CPP_USE_STD_UNORDERED_MAP
template <typename TKey, typename TValue, typename THash, typename TEqual>
using HeCppUnorderedMap = std::unordered_map<TKey, TValue, THash, TEqual>;
#else
template <typename TKey, typename TValue, typename THash, typename TEqual>
using HeCppUnorderedMap = he_cpp_custom::UnorderedMap<TKey, TValue, THash, TEqual>;
#endif

#if HE_CPP_USE_STD_UNORDERED_SET
template <typename TValue, typename THash, typename TEqual>
using HeCppUnorderedSet = std::unordered_set<TValue, THash, TEqual>;
#else
template <typename TValue, typename THash, typename TEqual>
using HeCppUnorderedSet = he_cpp_custom::UnorderedSet<TValue, THash, TEqual>;
#endif

#if HE_CPP_RUNTIME_USE_CUSTOM_HASH
namespace he_cpp_runtime_detail {

/// <summary>
/// Selects standard hashing for the selected standard string while routing every other custom-storage type through the provider.
/// </summary>
template <typename TValue, bool UseStandardHash>
struct HashSelector;

#if HE_CPP_USE_STD_STRING
template <typename TValue>
struct HashSelector<TValue, true> : std::hash<TValue> {
};
#endif

template <typename TValue>
struct HashSelector<TValue, false> : he_cpp_custom::Hash<TValue> {
};

}

template <typename TValue>
struct HeCppHash : he_cpp_runtime_detail::HashSelector<
    TValue,
    HE_CPP_USE_STD_STRING && std::is_same_v<TValue, HeCppRawString>> {
};
#else
template <typename TValue>
struct HeCppHash : std::hash<TValue> {
};
#endif

/// <summary>Hashes managed string contents and null state consistently across standard and custom byte-storage providers.</summary>
template <>
struct HeCppHash<HeCppString> {
    /// <summary>Computes an FNV UTF16-unit hash with a distinct leading null-state byte, keeping equal managed strings in the same hash bucket.</summary>
    std::size_t operator()(const HeCppString& value) const {
        std::size_t hash = static_cast<std::size_t>(2166136261u);
        hash = (hash ^ static_cast<std::size_t>(value.is_null() ? 0 : 1)) * static_cast<std::size_t>(16777619u);
        size_t offset = 0; char16_t pending = 0;
        while (offset < value.size() || pending != 0) {
            const char16_t unit = HeCppUnicode::Next(value.data(), value.size(), offset, pending);
            hash = (hash ^ static_cast<size_t>(unit)) * static_cast<std::size_t>(16777619u);
        }
        return hash;
    }
};

namespace he_cpp_runtime_detail {

/// <summary>
/// Terminates a runtime operation that cannot return a value when no provider supplies a fatal hook.
/// </summary>
[[noreturn]] inline void DefaultFail(const char* message) {
    (void)message;
#if HE_CPP_RUNTIME_HAS_STD_ABORT
    std::abort();
#elif defined(__GNUC__) || defined(__clang__)
    __builtin_trap();
#else
#error "The selected runtime has no standard abort facility and this compiler has no supported trap intrinsic. Provide HE_CPP_RUNTIME_PROVIDER_HEADER with he_cpp_custom::Fail(const char*)."
#endif
}

/// <summary>Reads diagnostics from value exceptions and managed exception factory pointers.</summary>
template <typename TException>
inline const char* ExceptionMessage(const TException& exception) {
    if constexpr (std::is_pointer_v<TException>) {
        return exception == nullptr ? "Cannot raise a null exception." : exception->what();
    } else {
        return exception.what();
    }
}
/// <summary>
/// Raises an owned exception pointer, or routes fatal-only profiles to their unchanged non-returning failure hook.
/// </summary>
/// <typeparam name="TException">Exception value type raised by the runtime operation.</typeparam>
/// <param name="exception">Value copied into a new typed exception allocation, or an existing pointer transferred unchanged.</param>
/// <remarks>With exceptions enabled, a consuming handler must delete the pointer; a rethrowing handler preserves it for the next owner.</remarks>
template <typename TException>
[[noreturn]] inline void Raise(const TException& exception) {
#if HE_CPP_USE_EXCEPTIONS
    // Generated managed catches receive owning pointers. Existing pointers transfer
    // unchanged; values acquire independent storage without slicing their static type.
    if constexpr (std::is_pointer_v<TException>) {
        throw exception;
    } else {
        throw new TException(exception);
    }
#else
#if defined(HE_CPP_RUNTIME_PROVIDER_HEADER)
    he_cpp_custom::Fail(ExceptionMessage(exception));
#else
    DefaultFail(ExceptionMessage(exception));
#endif
#endif
}

}

/// <summary>
/// Raises an owned typed pointer using C++ exceptions, or invokes the unchanged fatal provider hook.
/// </summary>
/// <typeparam name="TException">Exception value type raised by the runtime operation.</typeparam>
/// <param name="exception">Value copied into a new typed exception allocation, or an existing pointer transferred unchanged.</param>
/// <remarks>With exceptions enabled, a consuming handler must delete the pointer; a rethrowing handler preserves it for the next owner.</remarks>
template <typename TException>
[[noreturn]] inline void he_cpp_raise(const TException& exception) {
    he_cpp_runtime_detail::Raise(exception);
}

/// <summary>
/// Raises one runtime exception from a value-returning function without inventing a fallback result.
/// </summary>
/// <typeparam name="TResult">Result type of the surrounding value-returning function.</typeparam>
/// <typeparam name="TException">Exception value type raised by the runtime operation.</typeparam>
/// <param name="exception">Value copied into owned typed storage, or an existing exception pointer passed through without cloning.</param>
/// <remarks>A consuming catch deletes the pointer; rethrow transfers cleanup to the next handler. Fatal-only behavior is unchanged.</remarks>
template <typename TResult, typename TException>
[[noreturn]] inline TResult he_cpp_raise_value(const TException& exception) {
    he_cpp_runtime_detail::Raise(exception);
}

/// <summary>
/// Binds one leading argument to a callable, matching the single-receiver form generated delegate
/// construction uses. The bound callable is invoked through he_cpp_alg::Invoke rather than the
/// hosted C++20 bind_front library addition, which some freestanding targets either lack or ship
/// incompletely. Member-function pointers with a pointer or a reference receiver are both
/// supported; pointer-to-data-member receivers are not.
/// </summary>
/// <typeparam name="TCallable">Callable bound ahead of its trailing arguments.</typeparam>
/// <typeparam name="TBound">Leading argument bound to the callable.</typeparam>
/// <param name="callable">Callable invoked with the bound argument first.</param>
/// <param name="bound">Leading argument forwarded as the callable's first parameter.</param>
/// <returns>A callable accepting the callable's remaining arguments.</returns>
template <typename TCallable, typename TBound>
inline auto he_cpp_bind_front(TCallable callable, TBound bound) {
    return [callable, bound](auto&&... arguments) -> decltype(auto) {
        return he_cpp_alg::Invoke(callable, bound, he_cpp_alg::Forward<decltype(arguments)>(arguments)...);
    };
}


