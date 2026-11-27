using System.Security.Cryptography;
using System.Text.Json;

namespace AccountSwapper;

internal static class AuthAutomation
{
    private static byte[] DecodeTotpSecret(string value)
    {
        string normalized = value.Trim().Replace(" ", "").Replace("-", "");
        if (normalized.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) normalized = normalized[2..];
        if (normalized.Length > 0 && normalized.Length % 2 == 0 && normalized.All(Uri.IsHexDigit))
            return Convert.FromHexString(normalized);
        string base32 = normalized.TrimEnd('=').ToUpperInvariant();
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        if (base32.Length > 0 && base32.All(c => alphabet.Contains(c)))
        {
            var result = new List<byte>();
            int buffer = 0, bits = 0;
            foreach (char character in base32)
            {
                buffer = (buffer << 5) | alphabet.IndexOf(character);
                bits += 5;
                if (bits >= 8)
                {
                    bits -= 8;
                    result.Add((byte)(buffer >> bits));
                    buffer &= (1 << bits) - 1;
                }
            }
            if (result.Count == 0 || (bits > 0 && buffer != 0)) throw new FormatException("Invalid Base32 secret.");
            return result.ToArray();
        }
        return Convert.FromBase64String(normalized);
    }
    public static string CreateScript(string email, string password, string secret)
    {
        string code = "";
        try
        {
            byte[] key = DecodeTotpSecret(secret);
            long counter = DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30;
            byte[] bytes = BitConverter.GetBytes(counter);
            if (BitConverter.IsLittleEndian) Array.Reverse(bytes);
            byte[] hash = HMACSHA1.HashData(key, bytes);
            int offset = hash[^1] & 15;
            int value = ((hash[offset] & 127) << 24) | (hash[offset + 1] << 16) | (hash[offset + 2] << 8) | hash[offset + 3];
            code = (value % 1000000).ToString("D6");
        }
        catch (FormatException) { }
        var values = JsonSerializer.Serialize(new { email, password, code });
        string script = @"(() => {
          const credentials = " + values + @";
          const path = location.pathname;
          const pageText = (document.body?.innerText || '').toLowerCase();
          const phoneField = document.querySelector('input[type=""tel""], input[autocomplete=""tel""], input[name*=""phone"" i], input[id*=""phone"" i]');
          const phonePage = /phone|sms|telephone/.test(path.toLowerCase()) || !!phoneField || /(?:verify|confirm|enter|add|use|verification).{0,50}(?:phone number|mobile number)|(?:phone number|mobile number).{0,50}(?:verify|confirm|verification)|(?:подтверд|укаж|введ).{0,50}(?:номер телефона|номер мобильного)|(?:код|code).{0,30}(?:sms|смс)/i.test(pageText);
          if (phonePage) return 'phone-required';
          if (path.startsWith('/email-verification')) {
            if (!credentials.password) return;
            const passwordLink = document.querySelector('a[href*=""/log-in/password""]');
            if (passwordLink && !passwordLink.dataset.swapperClicked) {
              passwordLink.dataset.swapperClicked = '1';
              passwordLink.click();
            }
            return;
          }
          let input, value;
          if (path.startsWith('/log-in/password')) {
            input = document.querySelector('input[type=""password""]:not([disabled]):not([readonly])');
            value = credentials.password;
          } else if (path.startsWith('/mfa-challenge')) {
            input = document.querySelector('input[autocomplete=""one-time-code""]:not([disabled]), input[name=""code""]:not([disabled]), input[inputmode=""numeric""]:not([disabled]), input[type=""text""]:not([disabled])');
            value = credentials.code;
          } else if (path === '/log-in' || path === '/log-in/') {
            input = document.querySelector('input[type=""email""]:not([disabled]):not([readonly]), input[autocomplete=""username""]:not([disabled]):not([readonly]), input[name=""username""]:not([disabled]):not([readonly])');
            value = credentials.email;
          }
          if (!input || !value || input.dataset.swapperFilled || input.value) return;
          const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, 'value').set;
          setter.call(input, value);
          input.dispatchEvent(new Event('input', { bubbles: true }));
          input.dispatchEvent(new Event('change', { bubbles: true }));
          input.dataset.swapperFilled = '1';
          const form = input.closest('form');
          if (!form) return;
          setTimeout(() => {
            if (!input.isConnected) return;
            const button = form.querySelector('button[type=""submit""], input[type=""submit""]');
            if (button && !button.disabled) button.click();
          }, 500);
        })();";
        return script;
    }
}
