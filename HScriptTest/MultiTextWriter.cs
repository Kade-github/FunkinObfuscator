using System;
using System.Collections.Generic;
using System.Text;

namespace FunkinObfuscate
{
    class MultiTextWriter : TextWriter
    {
        private readonly TextWriter[] writers;
        public MultiTextWriter(params TextWriter[] writers)
        {
            this.writers = writers;
        }
        public override Encoding Encoding => Encoding.Default;
        public override void Write(char value)
        {
            foreach (var writer in writers)
            {
                writer.Write(value);
            }
        }
        public override void Write(string value)
        {
            foreach (var writer in writers)
            {
                writer.Write(value);
            }
        }
        public override void WriteLine(string value)
        {
            foreach (var writer in writers)
            {
                writer.WriteLine(value);
            }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                foreach (var writer in writers)
                {
                    writer.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
