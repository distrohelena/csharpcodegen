#include "binary-reader.hpp"
#include "helcpp_config.hpp"
#include "../../runtime/native_allocation.hpp"
#include "../../runtime/native_exceptions.hpp"
#include "../../runtime/native_endian.hpp"
#include "../../runtime/native_memory_ops.hpp"
#include "../../runtime/finally.hpp"

BinaryReader::BinaryReader(Stream& s, bool isLittleEndian)
    : stream(s), littleEndian(isLittleEndian) {
}

void BinaryReader::SetEndianness(bool isLittleEndian) {
    littleEndian = isLittleEndian;
}

template<typename T>
T BinaryReader::Read() {
    static_assert(std::is_arithmetic_v<T>, "Only arithmetic types are supported.");
    uint8_t buffer[sizeof(T)];

    if (stream.Read(buffer, 0, sizeof(T)) != sizeof(T)) {
#if HE_CPP_COMPACT_NATIVE_EXCEPTION_MESSAGES
        return he_cpp_raise_value<T>(EndOfStreamException());
#else
        return he_cpp_raise_value<T>(EndOfStreamException("Failed to read expected bytes"));
#endif
    }

    // The buffer holds the value in the wire byte order. Swap it into the
    // host's order only when the two disagree: reversing whenever the wire is
    // big-endian is correct on a little-endian CPU alone, and byte-swaps every
    // multi-byte value on a big-endian one.
    T value = 0;
    if (he_cpp_endian::NeedsSwap(littleEndian)) {
        he_cpp_endian::ReverseBytes(buffer, sizeof(T));
    }

    he_cpp_memory::Copy(&value, buffer, sizeof(T));
    return value;
}

HeCppVector<uint8_t> BinaryReader::ReadBytes(size_t count) {
    HeCppVector<uint8_t> buffer(count);
    if (stream.Read(buffer.data(), 0, count) != count) {
#if HE_CPP_COMPACT_NATIVE_EXCEPTION_MESSAGES
        return he_cpp_raise_value<HeCppVector<uint8_t>>(EndOfStreamException());
#else
        return he_cpp_raise_value<HeCppVector<uint8_t>>(EndOfStreamException("Failed to read expected bytes"));
#endif
    }
    return buffer;
}

uint8_t BinaryReader::ReadByte() {
    return static_cast<uint8_t>(stream.InternalReadByte());
}

int32_t BinaryReader::ReadInt32() { return Read<int32_t>(); }
uint32_t BinaryReader::ReadUInt32() { return Read<uint32_t>(); }
int16_t BinaryReader::ReadInt16() { return Read<int16_t>(); }
uint16_t BinaryReader::ReadUInt16() { return Read<uint16_t>(); }
int64_t BinaryReader::ReadInt64() { return Read<int64_t>(); }
uint64_t BinaryReader::ReadUInt64() { return Read<uint64_t>(); }
float BinaryReader::ReadSingle() { return Read<float>(); }
double BinaryReader::ReadDouble() { return Read<double>(); }

char* BinaryReader::ReadString() {
    uint32_t length = ReadUInt32();
    char* buffer = static_cast<char*>(he_cpp_memory::Allocate(length + 1));
    if (!buffer) {
#if HE_CPP_COMPACT_NATIVE_EXCEPTION_MESSAGES
        return he_cpp_raise_value<char*>(InvalidOperationException());
#else
        return he_cpp_raise_value<char*>(InvalidOperationException("Memory allocation failed"));
#endif
    }
    if (stream.Read(reinterpret_cast<uint8_t*>(buffer), 0, length) != length) {
        he_cpp_memory::Free(buffer);
#if HE_CPP_COMPACT_NATIVE_EXCEPTION_MESSAGES
        return he_cpp_raise_value<char*>(EndOfStreamException());
#else
        return he_cpp_raise_value<char*>(EndOfStreamException("Failed to read expected bytes"));
#endif
    }
    buffer[length] = '\0'; // Null-terminate the string
    return buffer;
}

void BinaryReader::Close() {
    stream.Close();
}

Array<uint8_t>* BinaryReader::ReadBytes(int32_t count) {
    if (count < 0) { return he_cpp_raise_value<Array<uint8_t>*>(ArgumentOutOfRangeException()); }
    Array<uint8_t>* result = new Array<uint8_t>(count);
    int32_t total = 0;
    auto cleanup = he_cpp_make_scope_exit([&]() { delete result; });
    {
        while (total < count) {
            size_t read = stream.Read(result->Data, static_cast<size_t>(total), static_cast<size_t>(count - total));
            if (read == 0) { break; }
            total += static_cast<int32_t>(read);
        }
        if (total != count) {
            Array<uint8_t>* shortened = new Array<uint8_t>(total);
            if (total > 0) { he_cpp_memory::Copy(shortened->Data, result->Data, static_cast<size_t>(total)); }
            return shortened;
        }
        Array<uint8_t>* complete = result; result = nullptr; return complete;
    }
}
