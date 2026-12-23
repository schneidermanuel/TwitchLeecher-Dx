using System;
using System.Xml.Linq;

namespace TwitchLeecher.Shared.Extensions
{
    public static class XmlExtensions
    {
        #region Checks

        public static void CheckNotNull(this XElement xel)
        {
            if (xel == null)
            {
                throw new ApplicationException("Element is null!");
            }
        }

        public static void CheckNotNull(this XAttribute xat)
        {
            if (xat == null)
            {
                throw new ApplicationException("Attribute is null!");
            }
        }

        public static void CheckValueNotNull(this XElement xel)
        {
            xel.CheckNotNull();

            if (xel.IsEmpty || xel.Value == null)
            {
                throw new ApplicationException("Incomplete element '" + xel.Name.LocalName + "': Value is null!");
            }
        }

        public static void CheckValueNotNullOrWhitespace(this XAttribute xat)
        {
            xat.CheckNotNull();

            if (string.IsNullOrWhiteSpace(xat.Value))
            {
                throw new ApplicationException("Incomplete attribute '" + xat.Name.LocalName + "': Value not specified!");
            }
        }

        public static void CheckValueNotNullOrWhitespace(this XElement xel)
        {
            xel.CheckNotNull();

            if (xel.IsEmpty || string.IsNullOrWhiteSpace(xel.Value))
            {
                throw new ApplicationException("Incomplete element '" + xel.Name.LocalName + "': Value not specified!");
            }
        }

        #endregion Checks

        #region XElement

        #region XElement Value Getters

        public static T GetValueAsEnum<T>(this XElement xel)
        {
            if (!typeof(T).IsEnum)
            {
                throw new ArgumentException("T must be an enumerated type!");
            }

            xel.CheckValueNotNullOrWhitespace();

            try
            {
                return (T)Enum.Parse(typeof(T), xel.Value);
            }
            catch (Exception ex)
            {
                throw new ApplicationException("Could not convert element value '" + xel.Value + "' into enum '" + typeof(T).FullName + "'!", ex);
            }
        }

        public static string GetValueAsString(this XElement xel, bool nullAllowed = false)
        {
            xel.CheckNotNull();

            if (!nullAllowed)
            {
                xel.CheckValueNotNull();
            }

            // XML stores new lines as \n
            return xel.Value.Replace(Environment.NewLine, "\n")
                .Replace("\r", "\n")
                .Replace("\n", Environment.NewLine);
        }

        public static int GetValueAsInt(this XElement xel)
        {
            xel.CheckValueNotNullOrWhitespace();

            try
            {
                return int.Parse(xel.Value);
            }
            catch (Exception ex)
            {
                throw new ApplicationException("Could not convert element value '" + xel.Value + "' into type '" + typeof(int).FullName + "'!", ex);
            }
        }

        public static double GetValueAsDouble(this XElement xel)
        {
            xel.CheckValueNotNullOrWhitespace();

            try
            {
                return double.Parse(xel.Value);
            }
            catch (Exception ex)
            {
                throw new ApplicationException("Could not convert element value '" + xel.Value + "' into type '" + typeof(double).FullName + "'!", ex);
            }
        }

        public static bool GetValueAsBool(this XElement xel)
        {
            xel.CheckValueNotNullOrWhitespace();

            try
            {
                return bool.Parse(xel.Value);
            }
            catch (Exception ex)
            {
                throw new ApplicationException("Could not convert element value '" + xel.Value + "' into type '" + typeof(bool).FullName + "'!", ex);
            }
        }

        #endregion XElement Value Getters

        #endregion XElement
    }
}