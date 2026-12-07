#ifndef BINARY_WRITER_HPP
#define BINARY_WRITER_HPP
#include "../../runtime/native_runtime.hpp"

#include "stream.hpp"
#include <type_traits>



class BinaryWriter {
private:
    Stream& stream;
    bool littleEndian;
    /// <summary>Requires a borrowed stream before a generated pointer constructor dereferences it.</summary>
    static Stream& RequireStream(Stream* value) { if (value == nullptr) { he_cpp_raise(ArgumentNullException()); } return *value; }

public:
    explicit BinaryWriter(Stream& s, bool isLittleEndian = true);
    /// <summary>Accepts generated managed stream pointers without transferring stream ownership.</summary>
    explicit BinaryWriter(Stream* s, bool isLittleEndian = true) : BinaryWriter(RequireStream(s), isLittleEndian) {}
    /// <summary>Exposes the stream borrowed by this writer.</summary>
    Stream* get_BaseStream() { return &stream; }
    /// <summary>Matches managed disposal while leaving stream storage with its owner.</summary>
    void Dispose() { Close(); }

    void SetEndianness(bool isLittleEndian);

    template<typename T>
    void Write(T value);

    /// <summary>Writes a managed byte array immediately without retaining its storage.</summary>
    void Write(Array<uint8_t>* data) { if (data == nullptr) { he_cpp_raise(ArgumentNullException()); return; } stream.Write(data->Data, 0, static_cast<size_t>(data->Length)); }
    void WriteBytes(const HeCppVector<uint8_t>& data);
    void WriteByte(uint8_t value);
    void WriteInt32(int32_t value);
    void WriteUInt32(uint32_t value);
    void WriteInt16(int16_t value);
    void WriteUInt16(uint16_t value);
    void WriteInt64(int64_t value);
    void WriteUInt64(uint64_t value);
    void WriteFloat(float value);
    void WriteDouble(double value);
    void WriteString(const HeCppString& str);

    void Flush();
    void Close();
};

#endif // BINARY_WRITER_HPP
