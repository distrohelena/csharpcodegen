#ifndef BINARY_READER_HPP
#define BINARY_READER_HPP
#include "../../runtime/native_runtime.hpp"

#include "stream.hpp"
#include <type_traits>



class BinaryReader {
private:
    Stream& stream;
    bool littleEndian;
    /// <summary>Requires a borrowed stream before a generated pointer constructor dereferences it.</summary>
    static Stream& RequireStream(Stream* value) { if (value == nullptr) { he_cpp_raise(ArgumentNullException()); } return *value; }

public:
    explicit BinaryReader(Stream& s, bool isLittleEndian = true);
    /// <summary>Accepts generated managed stream pointers without taking ownership.</summary>
    explicit BinaryReader(Stream* s, bool isLittleEndian = true) : BinaryReader(RequireStream(s), isLittleEndian) {}
    /// <summary>Exposes the stream borrowed by this reader.</summary>
    Stream* get_BaseStream() { return &stream; }
    /// <summary>Matches managed disposal; the surrounding owner deletes stream storage.</summary>
    void Dispose() { Close(); }
    /// <summary>Returns an independently owned managed array, shortened on EOF like BinaryReader.ReadBytes(int).</summary>
    Array<uint8_t>* ReadBytes(int32_t count);

    void SetEndianness(bool isLittleEndian);

    template<typename T>
    T Read();

    HeCppVector<uint8_t> ReadBytes(size_t count);
    uint8_t ReadByte();
    int32_t ReadInt32();
    uint32_t ReadUInt32();
    int16_t ReadInt16();
    uint16_t ReadUInt16();
    int64_t ReadInt64();
    uint64_t ReadUInt64();
    float ReadSingle();
    double ReadDouble();
    char* ReadString();

    void Close();
};

#endif // BINARY_READER_HPP
