using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Gatehouse.Domain.Exceptions
{
    [System.Serializable]
    public class InvalidRollwoutPercentageException : System.Exception
    {
        public InvalidRollwoutPercentageException() { }
        public InvalidRollwoutPercentageException(string message) : base(message) { }
        public InvalidRollwoutPercentageException(string message, System.Exception inner) : base(message, inner) { }
        protected InvalidRollwoutPercentageException(
            System.Runtime.Serialization.SerializationInfo info,
            System.Runtime.Serialization.StreamingContext context) : base(info, context) { }
    }

}