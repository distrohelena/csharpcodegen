#pragma once
#include "../runtime/native_runtime.hpp"
#include "../runtime/native_exceptions.hpp"
#include "../runtime/native_algorithm.hpp"
#include "../runtime/native_unicode.hpp"

#include <cstdint>
#include <cstddef>
#if HE_CPP_USE_STD_STRING
#include <charconv>
#endif
#include <cstdlib>
#ifndef HE_CPP_USE_STD_MATH
#define HE_CPP_USE_STD_MATH 1
#endif
#if HE_CPP_USE_STD_MATH
#include <cmath>
#endif
#include <limits>
#include <type_traits>



/// <summary>
/// Provides lightweight managed numeric helpers used by transpiled static primitive calls.
/// </summary>
class Number {
public:
    inline static constexpr double Epsilon = 2.2204460492503131e-16;

    /// <summary>
    /// Attempts to parse a signed 32-bit integer with the rules of managed <c>int.TryParse</c>: optional surrounding
    /// whitespace, an optional leading sign and decimal digits only.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <param name="value">Parsed value when the conversion succeeds; zero otherwise.</param>
    /// <returns>True when parsing succeeds; otherwise false.</returns>
    static bool TryParse(const HeCppString& text, int32_t& value) {
        bool overflow = false;
        return TryParseInt32(text, value, overflow);
    }

    /// <summary>
    /// Attempts to parse a double-precision value with the invariant-culture rules of managed <c>double.TryParse</c>:
    /// optional surrounding whitespace, an optional sign, digits with optional ',' group separators before the decimal
    /// point, an optional '.' fraction, an optional exponent, or the symbols Infinity, -Infinity and NaN (any case).
    /// The syntax is validated here and the digits are then rounded correctly by the C library.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <param name="value">Parsed value when the conversion succeeds; zero otherwise.</param>
    /// <returns>True when parsing succeeds; otherwise false.</returns>
    static bool TryParse(const HeCppString& text, double& value) {
        value = 0.0;
        const char* characters = text.data();
        std::size_t begin = 0;
        std::size_t end = text.size();
        if (characters == nullptr) {
            return false;
        }

        while (begin < end && IsParseWhitespace(characters[begin])) {
            ++begin;
        }

        while (end > begin && IsParseWhitespace(characters[end - 1])) {
            --end;
        }

        bool negative = false;
        std::size_t index = begin;
        if (index < end && (characters[index] == '-' || characters[index] == '+')) {
            negative = characters[index] == '-';
            ++index;
        }

        if (MatchesIgnoringCase(characters + index, end - index, "infinity")) {
            value = negative ? -he_cpp_alg::Infinity<double>() : he_cpp_alg::Infinity<double>();
            return true;
        }

        if (index == begin && MatchesIgnoringCase(characters + index, end - index, "nan")) {
            value = he_cpp_alg::Infinity<double>() - he_cpp_alg::Infinity<double>();
            return true;
        }

        // Copy the validated number without group separators so strtod sees one canonical spelling.
        char buffer[512];
        std::size_t length = 0;
        if (negative) {
            buffer[length++] = '-';
        }

        std::size_t digits = 0;
        bool previousWasDigit = false;
        while (index < end && ((characters[index] >= '0' && characters[index] <= '9') || (characters[index] == ',' && previousWasDigit))) {
            if (characters[index] != ',') {
                if (length + 1 >= sizeof(buffer)) {
                    return false;
                }

                buffer[length++] = characters[index];
                ++digits;
                previousWasDigit = true;
            }

            ++index;
        }

        if (index < end && characters[index] == '.') {
            if (length + 1 >= sizeof(buffer)) {
                return false;
            }

            buffer[length++] = '.';
            ++index;
            while (index < end && characters[index] >= '0' && characters[index] <= '9') {
                if (length + 1 >= sizeof(buffer)) {
                    return false;
                }

                buffer[length++] = characters[index++];
                ++digits;
            }
        }

        if (digits == 0) {
            return false;
        }

        if (index < end && (characters[index] == 'e' || characters[index] == 'E')) {
            if (length + 2 >= sizeof(buffer)) {
                return false;
            }

            buffer[length++] = 'e';
            ++index;
            if (index < end && (characters[index] == '-' || characters[index] == '+')) {
                buffer[length++] = characters[index++];
            }

            std::size_t exponentDigits = 0;
            while (index < end && characters[index] >= '0' && characters[index] <= '9') {
                if (length + 1 >= sizeof(buffer)) {
                    return false;
                }

                buffer[length++] = characters[index++];
                ++exponentDigits;
            }

            if (exponentDigits == 0) {
                return false;
            }
        }

        if (index != end) {
            return false;
        }

        buffer[length] = '\0';
#if defined(__STDC_HOSTED__) && !__STDC_HOSTED__
        // The PS1 SDK has no strtod. Keep invalid input handling above and report a missing
        // conversion facility for valid decimal text, as in the invariant overload.
        return he_cpp_raise_value<bool>(NotSupportedException("Decimal parsing requires hosted character conversion."));
#else
        value = std::strtod(buffer, nullptr);
        return true;
#endif
    }

    /// <summary>
    /// Attempts to parse a single-precision value with the same invariant rules as the double-precision overload.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <param name="value">Parsed value when the conversion succeeds; zero otherwise.</param>
    /// <returns>True when parsing succeeds; otherwise false.</returns>
    static bool TryParse(const HeCppString& text, float& value) {
        double parsed = 0.0;
        bool parsedSuccessfully = TryParse(text, parsed);
        value = parsedSuccessfully ? static_cast<float>(parsed) : 0.0f;
        return parsedSuccessfully;
    }

    /// <summary>
    /// Parses a double-precision value like managed <c>double.Parse</c> with the invariant culture.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <returns>The parsed value.</returns>
    static double ParseDouble(const HeCppString& text) {
        double value = 0.0;
        if (!TryParse(text, value)) {
            he_cpp_raise(FormatException("The input string was not in a correct format."));
        }

        return value;
    }

    /// <summary>
    /// Parses a single-precision value like managed <c>float.Parse</c> with the invariant culture.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <returns>The parsed value.</returns>
    static float ParseSingle(const HeCppString& text) {
        float value = 0.0f;
        if (!TryParse(text, value)) {
            he_cpp_raise(FormatException("The input string was not in a correct format."));
        }

        return value;
    }

    /// <summary>
    /// Parses a signed 32-bit integer like managed <c>int.Parse</c>.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <returns>The parsed value.</returns>
    static int32_t ParseInt32(const HeCppString& text) {
        int32_t value = 0;
        bool overflow = false;
        if (!TryParseInt32(text, value, overflow)) {
            if (overflow) {
                he_cpp_raise(OverflowException("Value was either too large or too small for an Int32."));
            }

            he_cpp_raise(FormatException("The input string was not in a correct format."));
        }

        return value;
    }

    /// <summary>Parses NumberStyles.Float with the invariant provider into a fixed IEEE64 value, including managed nonfinite and range semantics.</summary>
    /// <param name="text">Invariant decimal text or a managed NaN/Infinity token.</param>
    /// <param name="value">Parsed value on success; positive zero on failure.</param>
    /// <returns>True for a complete managed token, including overflow to infinity and underflow to signed zero.</returns>
    static bool TryParseInvariantDouble(const HeCppString& text, double& value) {
        value = 0.0;
#if HE_CPP_USE_STD_STRING
        static_assert(sizeof(double) == 8 && std::numeric_limits<double>::is_iec559, "Double parsing requires IEEE64 double.");
        if (TryParseDoubleSpecialValue(text, value)) {
            return true;
        }
        if (text.empty()) { return false; }
        const char* begin = text.data();
        const char* end = begin + text.size();
        while (begin != end && IsDoubleNumberWhitespace(*begin)) {
            ++begin;
        }
        if (begin != end && *begin == '+') {
            ++begin;
            if (begin != end && (*begin == '+' || *begin == '-')) {
                return false;
            }
        }
        const bool negative = begin != end && *begin == '-';
        const char* firstDigit = begin + (negative ? 1 : 0);
        if (firstDigit == end || !((*firstDigit >= '0' && *firstDigit <= '9') || *firstDigit == '.')) {
            return false;
        }
        double parsed = 0.0;
        std::from_chars_result parsedResult = std::from_chars(begin, end, parsed, std::chars_format::general);
        if (parsedResult.ec == std::errc::invalid_argument) {
            return false;
        }
        const char* tail = parsedResult.ptr;
        while (tail != end && IsDoubleNumberWhitespace(*tail)) {
            ++tail;
        }
        while (tail != end && *tail == '\0') {
            ++tail;
        }
        if (tail != end) {
            return false;
        }
        if (parsedResult.ec == std::errc::result_out_of_range) {
            parsed = IsDoubleParseOverflow(begin, parsedResult.ptr) ? he_cpp_alg::Infinity<double>() : 0.0;
            value = negative ? -parsed : parsed;
            return true;
        }
        value = parsed;
        return true;
#else
        return he_cpp_raise_value<bool>(NotSupportedException("Invariant Double parsing requires hosted character conversion."));
#endif
    }

    /// <summary>
    /// Determines whether the supplied single-precision value is positive infinity.
    /// </summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>True when the value is positive infinity; otherwise false.</returns>
    static bool IsPositiveInfinity(float value) {
#if HE_CPP_USE_STD_MATH
        return std::isinf(value) && value > 0.0f;
#else
        return value == he_cpp_alg::Infinity<float>();
#endif
    }

    /// <summary>
    /// Determines whether the supplied double-precision value is positive infinity.
    /// </summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>True when the value is positive infinity; otherwise false.</returns>
    static bool IsPositiveInfinity(double value) {
#if HE_CPP_USE_STD_MATH
        return std::isinf(value) && value > 0.0;
#else
        return value == he_cpp_alg::Infinity<double>();
#endif
    }

    /// <summary>
    /// Determines whether the supplied single-precision value is not-a-number.
    /// </summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>True when the value is NaN; otherwise false.</returns>
    static bool IsNaN(float value) {
#if HE_CPP_USE_STD_MATH
        return std::isnan(value);
#else
        return value != value;
#endif
    }

    /// <summary>
    /// Determines whether the supplied double-precision value is not-a-number.
    /// </summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>True when the value is NaN; otherwise false.</returns>
    static bool IsNaN(double value) {
#if HE_CPP_USE_STD_MATH
        return std::isnan(value);
#else
        return value != value;
#endif
    }

    /// <summary>
    /// Determines whether the supplied single-precision value is infinite.
    /// </summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>True when the value is infinite; otherwise false.</returns>
    static bool IsInfinity(float value) {
#if HE_CPP_USE_STD_MATH
        return std::isinf(value);
#else
        return IsPositiveInfinity(value) || value == -he_cpp_alg::Infinity<float>();
#endif
    }

    /// <summary>
    /// Determines whether the supplied double-precision value is infinite.
    /// </summary>
    /// <param name="value">Value to inspect.</param>
    /// <returns>True when the value is infinite; otherwise false.</returns>
    static bool IsInfinity(double value) {
#if HE_CPP_USE_STD_MATH
        return std::isinf(value);
#else
        return IsPositiveInfinity(value) || value == -he_cpp_alg::Infinity<double>();
#endif
    }

    /// <summary>
    /// Compares two integral or Boolean primitive values using managed value equality semantics.
    /// </summary>
    /// <typeparam name="T">Primitive type shared by both operands.</typeparam>
    /// <param name="left">Left primitive operand.</param>
    /// <param name="right">Right primitive operand.</param>
    /// <returns>True when both operands represent the same value; otherwise false.</returns>
    template <typename T>
    static bool Equals(const T& left, const T& right) {
        return left == right;
    }

    /// <summary>
    /// Compares two single-precision values while preserving managed equality for not-a-number values.
    /// </summary>
    /// <param name="left">Left single-precision operand.</param>
    /// <param name="right">Right single-precision operand.</param>
    /// <returns>True when both values are equal or both are not-a-number; otherwise false.</returns>
    static bool Equals(float left, float right) {
        return left == right || (IsNaN(left) && IsNaN(right));
    }

    /// <summary>
    /// Compares two double-precision values while preserving managed equality for not-a-number values.
    /// </summary>
    /// <param name="left">Left double-precision operand.</param>
    /// <param name="right">Right double-precision operand.</param>
    /// <returns>True when both values are equal or both are not-a-number; otherwise false.</returns>
    static bool Equals(double left, double right) {
        return left == right || (IsNaN(left) && IsNaN(right));
    }

    /// <summary>
    /// Evaluates primitive operands passed through a cross-type managed <c>Equals(object)</c> overload and reports unequal boxed types.
    /// </summary>
    /// <typeparam name="TLeft">Primitive receiver type.</typeparam>
    /// <typeparam name="TRight">Primitive argument type.</typeparam>
    /// <param name="left">Primitive receiver value.</param>
    /// <param name="right">Primitive argument value evaluated before comparison.</param>
    /// <returns>False because this helper is emitted only after overload resolution proves the managed primitive types differ.</returns>
    template <typename TLeft, typename TRight>
    static bool EqualsObject(const TLeft& left, const TRight& right) {
        (void)left;
        (void)right;
        return false;
    }

    /// <summary>
    /// Applies managed checked prefix increment semantics to one fixed-width integral value.
    /// </summary>
    /// <typeparam name="T">Integral operand type.</typeparam>
    /// <param name="value">Assignable value to validate and increment.</param>
    /// <returns>The incremented value.</returns>
    template <typename T>
    static T CheckedPreIncrement(T& value) {
        if (value == std::numeric_limits<T>::max()) {
            RaiseOverflow();
        }

        value = static_cast<T>(value + static_cast<T>(1));
        return value;
    }

    /// <summary>
    /// Applies managed checked postfix increment semantics to one fixed-width integral value.
    /// </summary>
    /// <typeparam name="T">Integral operand type.</typeparam>
    /// <param name="value">Assignable value to validate and increment.</param>
    /// <returns>The value captured before incrementing.</returns>
    template <typename T>
    static T CheckedPostIncrement(T& value) {
        if (value == std::numeric_limits<T>::max()) {
            RaiseOverflow();
        }

        T originalValue = value;
        value = static_cast<T>(value + static_cast<T>(1));
        return originalValue;
    }

    /// <summary>
    /// Applies managed checked prefix decrement semantics to one fixed-width integral value.
    /// </summary>
    /// <typeparam name="T">Integral operand type.</typeparam>
    /// <param name="value">Assignable value to validate and decrement.</param>
    /// <returns>The decremented value.</returns>
    template <typename T>
    static T CheckedPreDecrement(T& value) {
        if (value == std::numeric_limits<T>::lowest()) {
            RaiseOverflow();
        }

        value = static_cast<T>(value - static_cast<T>(1));
        return value;
    }

    /// <summary>
    /// Applies managed checked postfix decrement semantics to one fixed-width integral value.
    /// </summary>
    /// <typeparam name="T">Integral operand type.</typeparam>
    /// <param name="value">Assignable value to validate and decrement.</param>
    /// <returns>The value captured before decrementing.</returns>
    template <typename T>
    static T CheckedPostDecrement(T& value) {
        if (value == std::numeric_limits<T>::lowest()) {
            RaiseOverflow();
        }

        T originalValue = value;
        value = static_cast<T>(value - static_cast<T>(1));
        return originalValue;
    }

    /// <summary>
    /// Applies managed checked same-type integral addition without mutating either operand.
    /// </summary>
    /// <typeparam name="T">Integral type shared by both operands and the result.</typeparam>
    /// <param name="left">Left value to add.</param>
    /// <param name="right">Right value to add.</param>
    /// <returns>The representable sum.</returns>
    template <typename T>
    static T CheckedAdd(const T& left, const T& right) {
        if constexpr (std::is_unsigned_v<T>) {
            if (right > std::numeric_limits<T>::max() - left) {
                RaiseOverflow();
            }
        } else {
            if ((right > static_cast<T>(0) && left > std::numeric_limits<T>::max() - right) ||
                (right < static_cast<T>(0) && left < std::numeric_limits<T>::lowest() - right)) {
                RaiseOverflow();
            }
        }

        return static_cast<T>(left + right);
    }

    /// <summary>
    /// Applies managed checked subtraction only after proving the signed or unsigned result is representable.
    /// </summary>
    /// <typeparam name="T">Promoted integral type shared by the operands and result.</typeparam>
    /// <param name="left">Minuend evaluated by the generated caller.</param>
    /// <param name="right">Subtrahend evaluated by the generated caller.</param>
    /// <returns>The representable difference.</returns>
    template <typename T>
    static T CheckedSubtract(const T& left, const T& right) {
        if constexpr (std::is_unsigned_v<T>) {
            if (left < right) {
                RaiseOverflow();
            }
        } else {
            if ((right > static_cast<T>(0) && left < std::numeric_limits<T>::lowest() + right) ||
                (right < static_cast<T>(0) && left > std::numeric_limits<T>::max() + right)) {
                RaiseOverflow();
            }
        }
        return static_cast<T>(left - right);
    }

    /// <summary>
    /// Validates integral multiplication using division bounds before executing an operation that could overflow.
    /// </summary>
    /// <typeparam name="T">Promoted integral type shared by the operands and result.</typeparam>
    /// <param name="left">First factor evaluated by the generated caller.</param>
    /// <param name="right">Second factor evaluated by the generated caller.</param>
    /// <returns>The representable product.</returns>
    template <typename T>
    static T CheckedMultiply(const T& left, const T& right) {
        if constexpr (std::is_unsigned_v<T>) {
            if (right != static_cast<T>(0) && left > std::numeric_limits<T>::max() / right) {
                RaiseOverflow();
            }
        } else {
            if (left > static_cast<T>(0)) {
                if ((right > static_cast<T>(0) && left > std::numeric_limits<T>::max() / right) ||
                    (right < static_cast<T>(0) && right < std::numeric_limits<T>::lowest() / left)) {
                    RaiseOverflow();
                }
            } else if (left < static_cast<T>(0)) {
                if ((right > static_cast<T>(0) && left < std::numeric_limits<T>::lowest() / right) ||
                    (right < static_cast<T>(0) && left < std::numeric_limits<T>::max() / right)) {
                    RaiseOverflow();
                }
            }
        }
        return static_cast<T>(left * right);
    }

    /// <summary>
    /// Preserves managed division-by-zero and signed minimum divided by minus one failures before native division.
    /// </summary>
    /// <typeparam name="T">Promoted integral type shared by the operands and result.</typeparam>
    /// <param name="left">Dividend evaluated by the generated caller.</param>
    /// <param name="right">Divisor evaluated by the generated caller.</param>
    /// <returns>The truncated representable quotient.</returns>
    template <typename T>
    static T CheckedDivide(const T& left, const T& right) {
        if (right == static_cast<T>(0)) {
            he_cpp_raise(DivideByZeroException());
        }
        if constexpr (std::is_signed_v<T>) {
            if (left == std::numeric_limits<T>::lowest() && right == static_cast<T>(-1)) {
                RaiseOverflow();
            }
        }
        return static_cast<T>(left / right);
    }

    /// <summary>
    /// Applies a managed checked conversion between fixed-width integral types.
    /// </summary>
    /// <typeparam name="TTarget">Integral destination type.</typeparam>
    /// <typeparam name="TSource">Integral source type.</typeparam>
    /// <param name="value">Source value whose representability must be validated.</param>
    /// <returns>The value converted to the destination type.</returns>
    template <typename TTarget, typename TSource>
    static TTarget CheckedCast(const TSource& value) {
        static_assert(std::is_integral_v<TTarget> && std::is_integral_v<TSource>);
        if (!IsRepresentable<TTarget>(value)) {
            RaiseOverflow();
        }

        return static_cast<TTarget>(value);
    }

    /// <summary>
    /// Applies managed checked addition when equivalent managed operands use different C++ integral representations on one target ABI.
    /// </summary>
    /// <typeparam name="TLeft">Integral representation that defines the managed result type.</typeparam>
    /// <typeparam name="TRight">Integral representation supplied by the right operand, such as one native integer literal.</typeparam>
    /// <param name="left">Left value to add.</param>
    /// <param name="right">Right value that must first be representable by the result type.</param>
    /// <returns>The representable sum expressed with the left operand's native type.</returns>
    template <typename TLeft, typename TRight>
    static TLeft CheckedAdd(const TLeft& left, const TRight& right) {
        TLeft convertedRight = CheckedCast<TLeft>(right);
        return CheckedAdd<TLeft>(left, convertedRight);
    }

    /// <summary>
    /// Applies managed checked same-type integral addition and writes the result only after proving it is representable.
    /// </summary>
    /// <typeparam name="T">Integral type shared by the target and value.</typeparam>
    /// <param name="left">Assignable target value.</param>
    /// <param name="right">Value to add to the target.</param>
    /// <returns>The validated sum written to the target.</returns>
    template <typename T>
    static T CheckedAddAssign(T& left, const T& right) {
        left = CheckedAdd(left, right);
        return left;
    }

    /// <summary>
    /// Returns a positive-infinity value for the requested floating-point type.
    /// </summary>
    /// <typeparam name="T">Floating-point type whose positive infinity should be returned.</typeparam>
    /// <returns>Positive-infinity constant for <typeparamref name="T"/>.</returns>
    template <typename T>
    static T PositiveInfinity() {
        return he_cpp_alg::Infinity<T>();
    }

    /// <summary>
    /// Returns a negative-infinity value for the requested floating-point type.
    /// </summary>
    /// <typeparam name="T">Floating-point type whose negative infinity should be returned.</typeparam>
    /// <returns>Negative-infinity constant for <typeparamref name="T"/>.</returns>
    template <typename T>
    static T NegativeInfinity() {
        return -he_cpp_alg::Infinity<T>();
    }

    /// <summary>
    /// Returns a quiet NaN value for the requested floating-point type.
    /// </summary>
    /// <typeparam name="T">Floating-point type whose NaN constant should be returned.</typeparam>
    /// <returns>Quiet NaN constant for <typeparamref name="T"/>.</returns>
    template <typename T>
    static T NaN() {
        return he_cpp_alg::QuietNaN<T>();
    }

    /// <summary>
    /// Produces a stable integer hash code for a primitive value using the native standard hash surface.
    /// </summary>
    /// <typeparam name="T">Primitive value type to hash.</typeparam>
    /// <param name="value">Value whose hash code should be produced.</param>
    /// <returns>Signed 32-bit hash code for the supplied value.</returns>
    template <typename T>
    static int32_t GetHashCode(const T& value) {
        return static_cast<int32_t>(HeCppHash<T>{}(value));
    }

private:
    /// <summary>Recognizes the ASCII whitespace permitted around NumberStyles.Float decimal numbers.</summary>
    /// <param name="value">Native text byte to inspect.</param>
    /// <returns>True for a space or horizontal/vertical ASCII whitespace.</returns>
    static bool IsDoubleNumberWhitespace(char value) {
        return value == ' ' || (value >= '\t' && value <= '\r');
    }

    /// <summary>Recognizes managed Unicode whitespace while trimming special doubleing-point symbols.</summary>
    /// <param name="value">Decoded Unicode scalar to inspect.</param>
    /// <returns>True for the Unicode White_Space characters accepted by managed symbol trimming.</returns>
    static bool IsDoubleSymbolWhitespace(uint32_t value) {
        return value == 0x20 || (value >= 0x09 && value <= 0x0d) || value == 0x85 || value == 0xa0 ||
            value == 0x1680 || (value >= 0x2000 && value <= 0x200a) || value == 0x2028 || value == 0x2029 ||
            value == 0x202f || value == 0x205f || value == 0x3000;
    }

    /// <summary>Compares an exact text slice with an ASCII invariant symbol using ordinal case folding.</summary>
    /// <param name="begin">First native byte of the candidate token.</param>
    /// <param name="end">One byte past the token.</param>
    /// <param name="symbol">Lowercase NUL-terminated invariant symbol.</param>
    /// <returns>True when the entire slice matches the symbol.</returns>
    static bool IsDoubleSymbol(const char* begin, const char* end, const char* symbol) {
        while (begin != end && *symbol != '\0') {
            char value = *begin++;
            if (value >= 'A' && value <= 'Z') {
                value = static_cast<char>(value + ('a' - 'A'));
            }
            if (value != *symbol++) {
                return false;
            }
        }
        return begin == end && *symbol == '\0';
    }

    /// <summary>Parses the managed NaN and Infinity spellings without accepting C/C++ abbreviations or NaN payload syntax.</summary>
    /// <param name="text">Native UTF8 text whose symbol whitespace follows managed Unicode trimming.</param>
    /// <param name="value">Receives the recognized nonfinite value.</param>
    /// <returns>True only for a complete optionally signed managed special symbol.</returns>
    static bool TryParseDoubleSpecialValue(const HeCppString& text, double& value) {
        size_t first = text.size();
        size_t last = 0;
        size_t offset = 0;
        while (offset < text.size()) {
            const size_t start = offset;
            const uint32_t point = HeCppUnicode::Decode(text.data(), text.size(), offset);
            if (!IsDoubleSymbolWhitespace(point)) {
                if (first == text.size()) {
                    first = start;
                }
                last = offset;
            }
        }
        if (first == text.size()) {
            return false;
        }
        const char* begin = text.data() + first;
        const char* end = text.data() + last;
        const bool negative = *begin == '-';
        if (*begin == '+' || negative) {
            ++begin;
        }
        if (IsDoubleSymbol(begin, end, "nan")) {
            value = he_cpp_alg::QuietNaN<double>();
            return true;
        }
        if (IsDoubleSymbol(begin, end, "infinity")) {
            value = negative ? -he_cpp_alg::Infinity<double>() : he_cpp_alg::Infinity<double>();
            return true;
        }
        return false;
    }

    /// <summary>Distinguishes decimal overflow from underflow after the native parser has validated an out-of-range token.</summary>
    /// <param name="begin">First byte of the signed decimal token.</param>
    /// <param name="end">One byte past the validated token.</param>
    /// <returns>True for magnitude overflow; false for underflow or an all-zero mantissa.</returns>
    static bool IsDoubleParseOverflow(const char* begin, const char* end) {
        if (begin != end && *begin == '-') {
            ++begin;
        }
        int64_t digits = 0;
        int64_t decimalPosition = -1;
        int64_t firstNonzero = -1;
        while (begin != end && *begin != 'e' && *begin != 'E') {
            const char value = *begin++;
            if (value == '.') {
                decimalPosition = digits;
            } else {
                if (value != '0' && firstNonzero < 0) {
                    firstNonzero = digits;
                }
                ++digits;
            }
        }
        if (firstNonzero < 0) {
            return false;
        }
        if (decimalPosition < 0) {
            decimalPosition = digits;
        }
        int64_t exponent = 0;
        bool negativeExponent = false;
        if (begin != end) {
            ++begin;
            negativeExponent = begin != end && *begin == '-';
            if (begin != end && (*begin == '+' || *begin == '-')) {
                ++begin;
            }
            const int64_t limit = std::numeric_limits<int64_t>::max() / 4;
            while (begin != end) {
                const int64_t digit = *begin++ - '0';
                exponent = exponent <= (limit - digit) / 10 ? exponent * 10 + digit : limit;
            }
        }
        if (negativeExponent) {
            exponent = -exponent;
        }
        return decimalPosition - firstNonzero - 1 + exponent >= 0;
    }

    /// <summary>
    /// Checks integral representability without depending on hosted C++20 utility helpers.
    /// </summary>
    template <typename TTarget, typename TSource>
    static bool IsRepresentable(TSource value) {
        if constexpr (std::is_signed_v<TSource> && std::is_signed_v<TTarget>) {
            return static_cast<intmax_t>(value) >= static_cast<intmax_t>(std::numeric_limits<TTarget>::lowest()) &&
                static_cast<intmax_t>(value) <= static_cast<intmax_t>(std::numeric_limits<TTarget>::max());
        } else if constexpr (std::is_signed_v<TSource>) {
            return value >= 0 &&
                static_cast<uintmax_t>(value) <= static_cast<uintmax_t>(std::numeric_limits<TTarget>::max());
        } else if constexpr (std::is_signed_v<TTarget>) {
            return value <= static_cast<uintmax_t>(std::numeric_limits<TTarget>::max());
        } else {
            return value <= static_cast<uintmax_t>(std::numeric_limits<TTarget>::max());
        }
    }

    /// <summary>
    /// Routes checked arithmetic overflow through the configured exception or fatal-failure policy.
    /// </summary>
    [[noreturn]] static void RaiseOverflow() {
        he_cpp_raise(OverflowException());
    }
private:
    /// <summary>
    /// Parses a signed 32-bit integer and reports whether a failure came from a well-formed number that does not fit.
    /// </summary>
    /// <param name="text">Source text to parse.</param>
    /// <param name="value">Parsed value when the conversion succeeds; zero otherwise.</param>
    /// <param name="overflow">Set to true when the text is a valid integer outside the Int32 range.</param>
    /// <returns>True when parsing succeeds; otherwise false.</returns>
    static bool TryParseInt32(const HeCppString& text, int32_t& value, bool& overflow) {
        value = 0;
        overflow = false;
        const char* characters = text.data();
        std::size_t begin = 0;
        std::size_t end = text.size();
        if (characters == nullptr) {
            return false;
        }

        while (begin < end && IsParseWhitespace(characters[begin])) {
            ++begin;
        }

        while (end > begin && IsParseWhitespace(characters[end - 1])) {
            --end;
        }

        bool negative = false;
        if (begin < end && (characters[begin] == '-' || characters[begin] == '+')) {
            negative = characters[begin] == '-';
            ++begin;
        }

        if (begin == end) {
            return false;
        }

        const uint32_t limit = negative ? 2147483648u : 2147483647u;
        uint32_t magnitude = 0;
        bool tooLarge = false;
        for (std::size_t index = begin; index < end; ++index) {
            const char character = characters[index];
            if (character < '0' || character > '9') {
                return false;
            }

            const uint32_t digit = static_cast<uint32_t>(character - '0');
            if (tooLarge || magnitude > (limit - digit) / 10u) {
                tooLarge = true;
                continue;
            }

            magnitude = magnitude * 10u + digit;
        }

        if (tooLarge) {
            overflow = true;
            return false;
        }

        value = negative
            ? (magnitude == 2147483648u ? std::numeric_limits<int32_t>::lowest() : -static_cast<int32_t>(magnitude))
            : static_cast<int32_t>(magnitude);
        return true;
    }

    /// <summary>
    /// Determines whether a character is whitespace that managed number parsing trims from both ends.
    /// </summary>
    /// <param name="character">Character to inspect.</param>
    /// <returns>True for space, tab, line feed, vertical tab, form feed or carriage return.</returns>
    static bool IsParseWhitespace(char character) {
        return character == ' ' || (character >= '\t' && character <= '\r');
    }

    /// <summary>
    /// Compares a character range with a lowercase ASCII symbol while ignoring case.
    /// </summary>
    /// <param name="characters">Start of the range to compare.</param>
    /// <param name="length">Number of characters in the range.</param>
    /// <param name="symbol">Lowercase ASCII symbol expected in full.</param>
    /// <returns>True when the range spells the symbol exactly; otherwise false.</returns>
    static bool MatchesIgnoringCase(const char* characters, std::size_t length, const char* symbol) {
        std::size_t index = 0;
        for (; symbol[index] != '\0'; ++index) {
            if (index >= length) {
                return false;
            }

            char character = characters[index];
            if (character >= 'A' && character <= 'Z') {
                character = static_cast<char>(character - 'A' + 'a');
            }

            if (character != symbol[index]) {
                return false;
            }
        }

        return index == length;
    }
};
