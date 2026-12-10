using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Xml;
using vMixControllerDataProvider;
using System.Windows;

namespace WeatherExternalDataProvider
{
    public class WeatherProvider : DependencyObject, IvMixDataProvider
    {
        public object PreviewKeyUp { get; set; }
        public object GotFocus { get; set; }
        public object LostFocus { get; set; }

        List<string> data = new List<string>();
        bool _retrievingData = false;
        private readonly object _dataSync = new object();

        public string[] Values
        {
            get
            {
                try
                {
                    WebRequest req = WebRequest.Create(string.Format("http://export.yandex.ru/weather-ng/forecasts/{0}.xml", _city));
                    req.Timeout = 10000;
                    if (!string.IsNullOrWhiteSpace(_apiKey))
                        req.Headers.Add("X-Yandex-API-Key", _apiKey);
                    if (!_retrievingData)
                    {
                        // Set the flag BEFORE issuing the request so the per-second poll cannot
                        // start another concurrent request until this one completes.
                        _retrievingData = true;
                        req.BeginGetResponse(new AsyncCallback(BeginGetResponseCallback), req);
                    }
                }
                catch (Exception)
                {
                    // Invalid ApiKey / malformed URL: reset the flag so a later poll can retry,
                    // and fall back to the current (possibly empty) data.
                    _retrievingData = false;
                }

                lock (_dataSync)
                    return data.ToArray();
            }
        }

        private void BeginGetResponseCallback(IAsyncResult ar)
        {
            try
            {
                XmlDocument doc = new XmlDocument();

                using (var response = (ar.AsyncState as WebRequest).EndGetResponse(ar))
                using (var stream = response.GetResponseStream())
                    doc.Load(stream);

                XmlNamespaceManager ns = new XmlNamespaceManager(doc.NameTable);
                ns.AddNamespace("yandex", "http://weather.yandex.ru/forecast");

                var nodes = doc.SelectNodes("//yandex:day_part[@typeid=5]", ns);
                lock (_dataSync)
                {
                    // Clear only after successful parsing so a failed request keeps the last data.
                    data.Clear();
                    foreach (var day in nodes.OfType<XmlElement>())
                    {
                        data.Add(day.SelectSingleNode("yandex:temperature", ns).InnerText);
                        data.Add(day.SelectSingleNode("yandex:weather_type", ns).InnerText);
                        data.Add(string.Format("http://yandex.st/weather/1.1.78/i/icons/48x48/{0}.png", day.SelectSingleNode("yandex:image-v3", ns).InnerText));
                    }
                }
            }
            catch (Exception)
            {

            }
            finally
            {
                // Always reset so the poll can start again even after a timeout or parse failure.
                _retrievingData = false;
            }
        }

        public string Country
        {
            get { return (string)GetValue(CountryProperty); }
            set { SetValue(CountryProperty, value); }
        }

        // Using a DependencyProperty as the backing store for Country.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CountryProperty =
            DependencyProperty.Register("Country", typeof(string), typeof(WeatherProvider), new PropertyMetadata("Россия"));


        internal string _city = "37099";
        public string City
        {
            get { return (string)GetValue(CityProperty); }
            set { SetValue(CityProperty, value); }
        }

        UIElement _customUI;

        public UIElement CustomUI
        {
            get
            {
                return _customUI??(_customUI = new OnWidgetUI() { Provider = this });
            }
        }

        public bool IsProvidingCustomProperties
        {
            get
            {
                return false;
            }
        }

        public int Period
        {
            get;

            set;
        }

        // Using a DependencyProperty as the backing store for City.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty CityProperty =
            DependencyProperty.Register("City", typeof(string), typeof(WeatherProvider), new PropertyMetadata("37099", CityChanged));

        private static void CityChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            (d as WeatherProvider)._city = (string)e.NewValue;
        }

        private string _apiKey = "";

        /// <summary>
        /// Yandex Weather API key, sent as the X-Yandex-API-Key request header.
        /// </summary>
        public string ApiKey
        {
            get { return _apiKey; }
            set
            {
                if (_apiKey == value) return;
                _apiKey = value;
            }
        }

        public List<object> GetProperties()
        {
            return new List<object>() { Country, City, ApiKey };
        }

        public void SetProperties(List<object> props)
        {
            if (props != null && props.Count >= 2)
            {
                Country = (string)props[0];
                City = (string)props[1];
                ApiKey = props.Count > 2 ? props[2] as string ?? "" : "";
            }
        }



        public void ShowProperties(System.Windows.Window owner)
        {
            PropertiesWindow _properties = new PropertiesWindow();
            _properties.Owner = owner;
            _properties.Provider = this;
            var previous = GetProperties();
            var result = _properties.ShowDialog();
            if (!(result.HasValue && result.Value))
                SetProperties(previous);
        }
    }
}
