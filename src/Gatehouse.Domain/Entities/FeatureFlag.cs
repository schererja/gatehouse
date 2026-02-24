using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Gatehouse.Domain.Entities
{
    public class FeatureFlag
    {
        public Guid Id { get; set; }
        public string Key { get; set; }
        public bool IsEnabled { get; set; }
        public int RolloutPercentage { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }

        public FeatureFlag()
        {

        }
        public FeatureFlag(string key, bool isEnabled, int rolloutPercentage)
        {
            Id = Guid.NewGuid();
            SetKey(key);

            IsEnabled = isEnabled;
            RolloutPercentage = rolloutPercentage;
            CreatedAt = DateTime.UtcNow;
            UpdatedAt = DateTime.UtcNow;
        }
        public void Update(string key, bool isEnabled, int rolloutPercentage)
        {
            Key = key;
            IsEnabled = isEnabled;
            RolloutPercentage = rolloutPercentage;
            UpdatedAt = DateTime.UtcNow;
        }

        public void Toggle()
        {
            IsEnabled = !IsEnabled;
            UpdatedAt = DateTime.UtcNow;
        }
        public bool IsEnabledFor(string userId, string env)
        {
            if (!IsEnabled)
            {
                return false;
            }
            if (RolloutPercentage == 100)
            {
                return true;
            }
            var bucket = DeterministicHash(userId + env);
        }
        private void SetKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key))
                throw new ArgumentException("Key cannot be null or empty.");

            Key = key;
        }

        private int DeterministicHash(string input)
        {
            // Simple hash function for demonstration purposes
            var hash = input.GetHashCode();
            return Math.Abs(hash) % 100;
        }

    }
}