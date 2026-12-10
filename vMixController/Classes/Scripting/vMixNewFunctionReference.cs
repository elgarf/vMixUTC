using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using vMixControllerSkin.Localization;

namespace vMixController.Classes.Scripting
{
    public enum NumericValueType
    {
        None,
        Integer,
        Float
    }

    [Serializable]
    public class vMixNewFunctionReference
    {
        public bool Native { get; set; }
        public string Description { get; set; }
        public string Function { get; set; }
        public string Category { get; set; }
        public string ValueName { get; set; }
        public bool MultipleMixes { get; set; }
        public NumericValueType NumericValue { get; set; }
        public string XPath { get; set; }
        public string XPathValue { get; set; }

        public string DirectPath { get; set; }
        public string DirectValueType { get; set; }

        public bool HasInput { get; set; }
        public bool HasValue { get; set; }
        public bool HasMix { get; set; }
        public bool HasDuration { get; set; }
        public bool HasChannel { get; set; }
        public bool HasIndex { get; set; }
        public bool HasSelectedName { get; set; }
        public bool IsBlock { get; set; }

        private string _formatString;

        public string FormatString
        {
            get { return _formatString; }
            set
            {
                var normalized = value ?? string.Empty;
                HasInput = normalized.Contains("$Input");
                HasValue = normalized.Contains("$Value");
                HasChannel = normalized.Contains("$Channel");
                HasMix = normalized.Contains("$Mix");
                HasDuration = normalized.Contains("$Duration");
                HasIndex = normalized.Contains("$SelectedIndex");
                HasSelectedName = normalized.Contains("$SelectedName");
                _formatString = normalized;
            }
        }

        public int Timeout { get; set; } = 5000;

        /// <summary>
        /// Tooltip text for the command list. Looks up the localized value by the
        /// function name and falls back to the English description (or the function
        /// name itself) when no translation exists yet.
        /// </summary>
        public string TooltipText
        {
            get
            {
                var english = string.IsNullOrWhiteSpace(Description) ? Function : Description;
                var key = $"Function.{Function}";
                return LocalizationManager.Instance.GetLocalizedOrOriginal(key, english);
            }
        }

        public override bool Equals(object obj)
        {
            return (obj is vMixNewFunctionReference) && Function == (obj as vMixNewFunctionReference).Function;
        }

        public override int GetHashCode()
        {
            if (Function != null)
                return Function.GetHashCode();
            else
                return 0;
        }

        public vMixNewFunctionReference()
        {

        }

        public string GetSignature()
        {
            var parameters = new List<string>();
            if (HasInput)
                parameters.Add("Input");
            if (HasValue)
                parameters.Add("Value");
            if (HasChannel)
                parameters.Add("Channel");
            if (HasMix)
                parameters.Add("Mix");
            if (HasDuration)
                parameters.Add("Duration");
            if (HasIndex)
                parameters.Add("SelectedIndex");
            if (HasSelectedName)
                parameters.Add("SelectedName");
            return parameters.Count > 0 ? Function + "(" + string.Join(", ", parameters) + ")" : Function;
        }

    }
}
