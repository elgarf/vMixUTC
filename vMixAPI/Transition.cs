using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Serialization;

namespace vMixAPI
{
    [Serializable]
    public class Transition
    {
        [XmlAttribute("number")]
        public int Number { get; set; }
        [XmlAttribute("duration")]
        public int Duration { get; set; }
        /// <summary>
        /// XML entry point for the vMix effect attribute. Known enum names parse normally;
        /// an unknown name (a transition added by a newer vMix) does not throw — with a
        /// strongly-typed enum property an unknown value makes XmlSerializer fail the
        /// whole State deserialization (see the catch in State.Create), which shows up
        /// as a permanent yellow sync status. On an unknown value Effect keeps its
        /// default and the raw name is preserved in UnknownEffectName for diagnostics.
        /// </summary>
        [XmlAttribute("effect")]
        public string EffectName
        {
            get { return Effect.ToString(); }
            set
            {
                TransitionEffect parsed;
                if (Enum.TryParse(value, out parsed))
                    Effect = parsed;
                else
                    UnknownEffectName = value;
            }
        }

        /// <summary>
        /// Raw effect name sent by vMix that the enum does not know; null when all values parsed.
        /// </summary>
        [XmlIgnore]
        public string UnknownEffectName { get; set; }

        [XmlIgnore]
        public TransitionEffect Effect { get; set; }
    }
}
