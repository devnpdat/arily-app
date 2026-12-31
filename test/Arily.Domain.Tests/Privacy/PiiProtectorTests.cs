using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace Arily.Privacy;

public class PiiProtectorTests
{
    private static PiiKeyRing NewRing(string kid = "k1", byte[]? enc = null, byte[]? index = null) =>
        new(kid,
            new Dictionary<string, byte[]> { [kid] = enc ?? RandomNumberGenerator.GetBytes(32) },
            index ?? RandomNumberGenerator.GetBytes(32));

    private static PiiProtector NewProtector() => new(NewRing());

    [Theory]
    [InlineData("0901234567")]
    [InlineData("12 Nguyễn Huệ, Phường Bến Nghé, Quận 1, TP.HCM")]
    [InlineData("")]
    public void Protect_then_Unprotect_round_trips(string plain)
    {
        var p = NewProtector();
        var cipher = p.Protect(plain)!;

        cipher.ShouldStartWith("enc:v1:k1:");
        p.Unprotect(cipher).ShouldBe(plain);
    }

    [Fact]
    public void Null_stays_null()
    {
        var p = NewProtector();
        p.Protect(null).ShouldBeNull();
        p.Unprotect(null).ShouldBeNull();
        p.BlindIndex(null).ShouldBeNull();
    }

    [Fact]
    public void Two_encryptions_of_same_value_differ()
    {
        var p = NewProtector();
        p.Protect("0901234567").ShouldNotBe(p.Protect("0901234567"));
    }

    [Fact]
    public void Tampered_ciphertext_throws()
    {
        var p = NewProtector();
        var cipher = p.Protect("0901234567")!;
        var blobStart = cipher.LastIndexOf(':') + 1;
        var blob = Convert.FromBase64String(cipher[blobStart..]);
        blob[^1] ^= 0x01; // đổi 1 byte của bản mã
        var tampered = cipher[..blobStart] + Convert.ToBase64String(blob);

        Should.Throw<CryptographicException>(() => p.Unprotect(tampered));
    }

    [Fact]
    public void Tampered_tag_throws()
    {
        var p = NewProtector();
        var cipher = p.Protect("0901234567")!;
        var blobStart = cipher.LastIndexOf(':') + 1;
        var blob = Convert.FromBase64String(cipher[blobStart..]);
        blob[12] ^= 0x01; // byte đầu của tag
        var tampered = cipher[..blobStart] + Convert.ToBase64String(blob);

        Should.Throw<CryptographicException>(() => p.Unprotect(tampered));
    }

    [Fact]
    public void Legacy_plaintext_is_returned_unchanged()
    {
        NewProtector().Unprotect("0901234567").ShouldBe("0901234567");
    }

    [Fact]
    public void Wrong_key_throws()
    {
        var cipher = NewProtector().Protect("0901234567");
        Should.Throw<CryptographicException>(() => NewProtector().Unprotect(cipher));
    }

    [Fact]
    public void Unknown_key_id_throws()
    {
        var cipher = new PiiProtector(NewRing("k9")).Protect("x");
        Should.Throw<CryptographicException>(() => NewProtector().Unprotect(cipher));
    }

    [Fact]
    public void Ciphertext_without_key_id_is_rejected()
    {
        // W-18 #7: dạng enc:v1:<base64> chưa từng được ghi ra; không đoán bằng khoá hiện tại.
        var p = NewProtector();
        var cipher = p.Protect("0901234567")!;
        var withoutKid = PiiProtector.Prefix + cipher[(cipher.LastIndexOf(':') + 1)..];

        var ex = Should.Throw<CryptographicException>(() => p.Unprotect(withoutKid));
        ex.Message.ShouldContain("key id");
        Should.Throw<CryptographicException>(() => p.Unprotect(PiiProtector.Prefix + ":" + cipher[(cipher.LastIndexOf(':') + 1)..]));
    }

    [Fact]
    public void Old_key_in_ring_still_decrypts_after_rotation()
    {
        var oldKey = RandomNumberGenerator.GetBytes(32);
        var newKey = RandomNumberGenerator.GetBytes(32);
        var index = RandomNumberGenerator.GetBytes(32);

        var oldCipher = new PiiProtector(new PiiKeyRing("k1", new Dictionary<string, byte[]> { ["k1"] = oldKey }, index))
            .Protect("0901234567");

        var rotated = new PiiProtector(new PiiKeyRing("k2",
            new Dictionary<string, byte[]> { ["k1"] = oldKey, ["k2"] = newKey }, index));

        rotated.Unprotect(oldCipher).ShouldBe("0901234567");
        rotated.Protect("0901234567").ShouldStartWith("enc:v1:k2:");
    }

    [Fact]
    public void BlindIndex_is_64_lowercase_hex_and_stable()
    {
        var p = NewProtector();
        var h = p.BlindIndex("0901234567")!;

        h.Length.ShouldBe(64);
        h.ShouldBe(h.ToLowerInvariant());
        p.BlindIndex("0901234567").ShouldBe(h);
        p.BlindIndex("0901234568").ShouldNotBe(h);
    }

    [Fact]
    public void BlindIndex_depends_on_index_key()
    {
        NewProtector().BlindIndex("0901234567").ShouldNotBe(NewProtector().BlindIndex("0901234567"));
    }

    [Theory]
    [InlineData("0901234567")]
    [InlineData("+84901234567")]
    [InlineData("84901234567")]
    [InlineData("090 123 4567")]
    [InlineData(" +84 90 123 45 67 ")]
    [InlineData("090.123.4567")]
    public void Normalized_phone_variants_share_the_same_blind_index(string variant)
    {
        var p = NewProtector();
        p.BlindIndex(PiiPhone.Normalize(variant)).ShouldBe(p.BlindIndex("0901234567"));
    }

    [Theory]
    [InlineData("0901234567", true)]
    [InlineData("+84 901 234 567", true)]
    [InlineData("Nguyễn Văn An", false)]
    [InlineData("ND001", false)]
    [InlineData("090", false)]
    public void LooksLikePhone_detects_phone_filters(string input, bool expected)
    {
        PiiPhone.LooksLikePhone(input).ShouldBe(expected);
    }

    [Fact]
    public void KeyRingFactory_throws_in_production_without_keys()
    {
        var env = new TestEnv("Production");
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();

        Should.Throw<InvalidOperationException>(() => PiiKeyRingFactory.Create(
            config, env, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance, _ => null));
    }

    [Fact]
    public void KeyRingFactory_uses_temporary_keys_in_test_and_reads_env_keys()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build();
        var logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        var temp = PiiKeyRingFactory.Create(config, new TestEnv("Test"), logger, _ => null);
        new PiiProtector(temp).Protect("x").ShouldNotBeNull();

        var enc = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var idx = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        string? Env(string n) => n == PiiKeyRingFactory.EncKeyVar ? enc : n == PiiKeyRingFactory.IndexKeyVar ? idx : null;
        var a = new PiiProtector(PiiKeyRingFactory.Create(config, new TestEnv("Production"), logger, Env));
        var b = new PiiProtector(PiiKeyRingFactory.Create(config, new TestEnv("Production"), logger, Env));
        b.Unprotect(a.Protect("0901234567")).ShouldBe("0901234567");
    }

    private static string NewKeyB64() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    private static PiiKeyRing CreateRing(
        Dictionary<string, string?> env,
        Microsoft.Extensions.Configuration.IConfiguration? config = null) =>
        PiiKeyRingFactory.Create(
            config ?? new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(),
            new TestEnv("Production"),
            Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance,
            n => env.TryGetValue(n, out var v) ? v : null);

    [Fact]
    public void KeyRingFactory_retired_key_still_decrypts_and_new_encryption_uses_current_kid()
    {
        var k1 = NewKeyB64();
        var k2 = NewKeyB64();
        var idx = NewKeyB64();

        var before = new PiiProtector(CreateRing(new()
        {
            [PiiKeyRingFactory.EncKeyVar] = k1,
            [PiiKeyRingFactory.KeyIdVar] = "k1",
            [PiiKeyRingFactory.IndexKeyVar] = idx,
        }));
        var oldCipher = before.Protect("0901234567")!;

        var after = new PiiProtector(CreateRing(new()
        {
            [PiiKeyRingFactory.EncKeyVar] = k2,
            [PiiKeyRingFactory.KeyIdVar] = "k2",
            [PiiKeyRingFactory.IndexKeyVar] = idx,
            [PiiKeyRingFactory.RetiredKeysVar] = $" k1 : {k1} ",
        }));

        after.Unprotect(oldCipher).ShouldBe("0901234567");
        after.Protect("0901234567")!.ShouldStartWith("enc:v1:k2:");
        after.BlindIndex("0901234567").ShouldBe(before.BlindIndex("0901234567"));
    }

    [Fact]
    public void KeyRingFactory_accepts_several_retired_keys()
    {
        var k1 = NewKeyB64();
        var k2 = NewKeyB64();
        var k3 = NewKeyB64();
        var idx = NewKeyB64();
        string Make(string kid, string key) => new PiiProtector(CreateRing(new()
        {
            [PiiKeyRingFactory.EncKeyVar] = key,
            [PiiKeyRingFactory.KeyIdVar] = kid,
            [PiiKeyRingFactory.IndexKeyVar] = idx,
        })).Protect("abc")!;

        var c1 = Make("k1", k1);
        var c2 = Make("k2", k2);
        var current = new PiiProtector(CreateRing(new()
        {
            [PiiKeyRingFactory.EncKeyVar] = k3,
            [PiiKeyRingFactory.KeyIdVar] = "k3",
            [PiiKeyRingFactory.IndexKeyVar] = idx,
            [PiiKeyRingFactory.RetiredKeysVar] = $"k1:{k1}, k2:{k2}",
        }));

        current.Unprotect(c1).ShouldBe("abc");
        current.Unprotect(c2).ShouldBe("abc");
    }

    public static IEnumerable<object[]> InvalidRetiredCases()
    {
        var good = NewKeyB64();
        var dup = NewKeyB64();
        var shortKey = Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
        const string badBase64 = "!!!not-base64-value!!!";

        yield return new object[] { "same kid as current", $"k2:{good}", new[] { good } };
        yield return new object[] { "bad kid pattern", $"bad kid!:{good}", new[] { good } };
        yield return new object[] { "kid too long", $"{new string('a', 17)}:{good}", new[] { good } };
        yield return new object[] { "duplicate kid", $"k1:{dup},k1:{good}", new[] { dup, good } };
        yield return new object[] { "invalid base64", $"k1:{badBase64}", new[] { badBase64 } };
        yield return new object[] { "key not 32 bytes", $"k1:{shortKey}", new[] { shortKey } };
        yield return new object[] { "missing colon", $"k1{good}", new[] { good } };
    }

    [Theory]
    [MemberData(nameof(InvalidRetiredCases))]
    public void KeyRingFactory_rejects_invalid_retired_keys_without_leaking_key_values(
        string caseName, string retired, string[] secrets)
    {
        _ = caseName;
        var enc = NewKeyB64();
        var idx = NewKeyB64();

        var ex = Should.Throw<InvalidOperationException>(() => CreateRing(new()
        {
            [PiiKeyRingFactory.EncKeyVar] = enc,
            [PiiKeyRingFactory.KeyIdVar] = "k2",
            [PiiKeyRingFactory.IndexKeyVar] = idx,
            [PiiKeyRingFactory.RetiredKeysVar] = retired,
        }));

        ex.Message.ShouldContain(PiiKeyRingFactory.RetiredKeysVar);
        foreach (var secret in secrets.Append(enc).Append(idx))
            ex.Message.ShouldNotContain(secret);
    }

    [Fact]
    public void KeyRingFactory_reads_retired_keys_from_key_file()
    {
        var k1 = NewKeyB64();
        var k2 = NewKeyB64();
        var idx = NewKeyB64();
        var oldCipher = new PiiProtector(CreateRing(new()
        {
            [PiiKeyRingFactory.EncKeyVar] = k1,
            [PiiKeyRingFactory.KeyIdVar] = "k1",
            [PiiKeyRingFactory.IndexKeyVar] = idx,
        })).Protect("0901234567")!;

        var path = System.IO.Path.GetTempFileName();
        try
        {
            System.IO.File.WriteAllText(path,
                "# khoá thử\n" +
                $"{PiiKeyRingFactory.EncKeyVar}={k2}\n" +
                $"{PiiKeyRingFactory.KeyIdVar}=k2\n" +
                $"{PiiKeyRingFactory.IndexKeyVar}={idx}\n" +
                $"{PiiKeyRingFactory.RetiredKeysVar}=\"k1:{k1}\"\n");
            var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [PiiKeyRingFactory.KeyFileConfig] = path })
                .Build();

            var protector = new PiiProtector(CreateRing(new(), config));

            protector.Unprotect(oldCipher).ShouldBe("0901234567");
            protector.Protect("x")!.ShouldStartWith("enc:v1:k2:");
        }
        finally
        {
            System.IO.File.Delete(path);
        }
    }

    private sealed class TestEnv : Volo.Abp.IAbpHostEnvironment
    {
        public TestEnv(string name) => EnvironmentName = name;
        public string? EnvironmentName { get; set; }
        public bool IsDevelopment() => EnvironmentName == "Development";
        public bool IsStaging() => EnvironmentName == "Staging";
        public bool IsProduction() => EnvironmentName == "Production";
        public bool IsEnvironment(string environmentName) => EnvironmentName == environmentName;
    }
}
