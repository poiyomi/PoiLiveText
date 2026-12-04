using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PoiLiveText
{
    public sealed class OscMessage
    {
        public string Address = "";
        public List<object> Arguments = new List<object>();

        public OscMessage() { }

        public OscMessage(string address, params object[] arguments)
        {
            Address = address;
            Arguments.AddRange(arguments);
        }
    }

    public static class Osc
    {
        public static byte[] Write(OscMessage message)
        {
            using (var stream = new MemoryStream())
            {
                Text(stream, message.Address);
                var tags = new StringBuilder(",");
                foreach (object argument in message.Arguments)
                    tags.Append(argument is int ? 'i' : argument is float ? 'f' : argument is string ? 's' : argument is bool flag ? (flag ? 'T' : 'F') : 'N');
                Text(stream, tags.ToString());
                foreach (object argument in message.Arguments)
                {
                    if (argument is int whole) Number(stream, whole);
                    else if (argument is float real) Number(stream, BitConverter.SingleToInt32Bits(real));
                    else if (argument is string text) Text(stream, text);
                }
                return stream.ToArray();
            }
        }

        static void Text(Stream stream, string text)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            stream.Write(bytes, 0, bytes.Length);
            for (int pad = 4 - bytes.Length % 4; pad > 0; pad--) stream.WriteByte(0);
        }

        static void Number(Stream stream, int value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        public static List<OscMessage> Read(byte[] data, int length)
        {
            var messages = new List<OscMessage>();
            try { Read(data, 0, length, messages, 0); }
            catch { }
            return messages;
        }

        static void Read(byte[] data, int start, int end, List<OscMessage> messages, int depth)
        {
            if (end - start < 4 || depth > 8) return;
            if (data[start] == '#')
            {
                int at = start + 16;
                while (at + 4 <= end)
                {
                    int size = Int(data, at);
                    at += 4;
                    if (size <= 0 || at + size > end) return;
                    Read(data, at, at + size, messages, depth + 1);
                    at += size;
                }
                return;
            }
            int position = start;
            var message = new OscMessage { Address = String(data, ref position, end) };
            if (position >= end || data[position] != ',') { messages.Add(message); return; }
            string tags = String(data, ref position, end);
            for (int i = 1; i < tags.Length; i++)
            {
                switch (tags[i])
                {
                    case 'i': message.Arguments.Add(Int(data, position)); position += 4; break;
                    case 'f': message.Arguments.Add(BitConverter.Int32BitsToSingle(Int(data, position))); position += 4; break;
                    case 's': case 'S': message.Arguments.Add(String(data, ref position, end)); break;
                    case 'T': message.Arguments.Add(true); break;
                    case 'F': message.Arguments.Add(false); break;
                    case 'h': case 'd': case 't': position += 8; break;
                    case 'c': case 'r': case 'm': position += 4; break;
                    case 'b': position += 4 + (Int(data, position) + 3) / 4 * 4; break;
                    case 'N': case 'I': break;
                    default: messages.Add(message); return;
                }
                if (position > end) break;
            }
            messages.Add(message);
        }

        static int Int(byte[] data, int at) => data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3];

        static string String(byte[] data, ref int position, int end)
        {
            int stop = position;
            while (stop < end && data[stop] != 0) stop++;
            string text = Encoding.UTF8.GetString(data, position, stop - position);
            position = stop + 4 - (stop - position) % 4;
            return text;
        }
    }
}
