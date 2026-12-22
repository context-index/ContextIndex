// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Infrastructure.UsageStatistics;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// The proof of work of a registration: the solver, and the registration against a fake receiver that checks the proof as the real one does.
/// No test touches the network. The vector is shared with the receiver (contextindex-stats, receiver/test/worker/vectors.test.ts).
/// </summary>
public sealed class ProofOfWorkTests
{
    private const string Vector = "AAECAwQFBgcICQoLDA0ODwAAAABq_Zi4.L0KFYMgo8XhT5qASH5EI6ts3wBWV7MTwabwY6Hm6mRU";
    private const string Plain = """{"schema":1,"productVersion":"1.0.0"}""";
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(1);

    private sealed class Clients(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private static Task<(string InstallationId, string Secret)?> RegisterAsync(FakeUsageReceiver receiver, CancellationToken cancellationToken = default) =>
        new UsageReceiverClient(new Clients(receiver), TimeProvider.System).RegisterAsync(new Uri(FakeUsageReceiver.Endpoint), "1.0.0", cancellationToken);

    private static List<string> Paths(FakeUsageReceiver receiver) => receiver.Requests.Select(r => r.Path).ToList();

    private static List<string> Registrations(FakeUsageReceiver receiver) =>
        receiver.Requests.Where(r => r.Path == "/v1/register").Select(r => Encoding.UTF8.GetString(r.Body)).ToList();

    [Theory]
    [InlineData(12, 3031)]
    [InlineData(18, 38730)]
    public void The_solver_matches_the_shared_vector(int bits, long counter)
    {
        Assert.Equal(counter, ProofOfWork.Solve(Vector, bits, Limit, default));
        Assert.True(ProofOfWork.IsSolution(Vector, counter, bits));
        Assert.False(ProofOfWork.IsSolution(Vector, counter - 1, bits));
    }

    [Fact]
    public void Leading_zero_bits_count_from_the_first_byte()
    {
        static byte[] Hash(params byte[] start) => [.. start, .. Enumerable.Repeat((byte)0xff, 32 - start.Length)];
        Assert.Equal(0, ProofOfWork.LeadingZeroBits(Hash(0xff)));
        Assert.Equal(7, ProofOfWork.LeadingZeroBits(Hash(0x01)));
        Assert.Equal(8, ProofOfWork.LeadingZeroBits(Hash(0, 0x80)));
        Assert.Equal(19, ProofOfWork.LeadingZeroBits(Hash(0, 0, 0x1f)));
        Assert.Equal(64, ProofOfWork.LeadingZeroBits(Hash(0, 0, 0, 0, 0, 0, 0, 0)));
        Assert.Equal(256, ProofOfWork.LeadingZeroBits(new byte[32]));
        Assert.Throws<ArgumentException>(() => ProofOfWork.LeadingZeroBits(new byte[31]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(12)]
    public void The_solver_finds_the_smallest_counter(int bits)
    {
        var challenge = new FakeUsageReceiver().IssueChallenge();
        var counter = ProofOfWork.Solve(challenge, bits, Limit, default);
        // As the wire format says it, without the solver's own buffer.
        long expected = 0;
        while (ProofOfWork.LeadingZeroBits(SHA256.HashData(Encoding.UTF8.GetBytes(FormattableString.Invariant($"{challenge}:{expected}")))) < bits) expected++;
        Assert.Equal(expected, counter);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("with space")]
    [InlineData("line\n")]
    [InlineData("\"},\"x\":{\"")]
    public void Only_the_text_of_a_challenge_is_worked_on(string? challenge)
    {
        Assert.False(ProofOfWork.IsChallenge(challenge));
        Assert.False(ProofOfWork.IsSolution(challenge!, 0, 0));
        Assert.Throws<ArgumentException>(() => ProofOfWork.Solve(challenge!, 1, Limit, default));
    }

    [Fact]
    public async Task The_work_has_limits_of_text_bits_and_time_and_stops_when_cancelled()
    {
        Assert.True(ProofOfWork.IsChallenge(new string('a', 200)));
        Assert.False(ProofOfWork.IsChallenge(new string('a', 201)));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProofOfWork.Solve("a", ProofOfWork.MaxBits + 1, Limit, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => ProofOfWork.Solve("a", -1, Limit, default));
        Assert.Null(ProofOfWork.Solve("a", ProofOfWork.MaxBits, TimeSpan.Zero, default));
        Assert.InRange(ProofOfWork.TimeLimit, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(9)); // below the ten minutes of a challenge

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        Assert.Throws<OperationCanceledException>(() => ProofOfWork.Solve("a", ProofOfWork.MaxBits, Limit, cancelled.Token));
        using var later = new CancellationTokenSource();
        var work = ProofOfWork.SolveAsync("a", ProofOfWork.MaxBits, later.Token);
        await later.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work);
    }

    [Fact]
    public async Task A_registration_gets_a_challenge_solves_it_and_sends_the_proof()
    {
        var receiver = new FakeUsageReceiver { PowBits = 8 };
        Assert.NotNull(await RegisterAsync(receiver));
        Assert.Equal(["/v1/pow-challenge", "/v1/register"], Paths(receiver));
        Assert.Empty(receiver.Requests[0].Body); // nothing about the caller
        Assert.Matches("""\A\{"schema":1,"productVersion":"1\.0\.0","pow":\{"challenge":"[A-Za-z0-9_-]{32}\.[A-Za-z0-9_-]{43}","counter":[0-9]+\}\}\z""",
            Assert.Single(Registrations(receiver)));
        Assert.Empty(receiver.PowErrors);
    }

    [Theory]
    [InlineData(null)] // a receiver from before the proof of work
    [InlineData(0)]
    public async Task Without_a_proof_of_work_the_registration_is_as_before(int? bits)
    {
        var receiver = new FakeUsageReceiver { PowBits = bits };
        Assert.NotNull(await RegisterAsync(receiver));
        Assert.Equal([Plain], Registrations(receiver));
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, """{"error":"not-configured"}""")]
    [InlineData(HttpStatusCode.OK, "[]")]
    [InlineData(HttpStatusCode.OK, "not json")]
    [InlineData(HttpStatusCode.OK, """{"challenge":"abc"}""")]
    [InlineData(HttpStatusCode.OK, """{"challenge":"abc","bits":"8"}""")]
    [InlineData(HttpStatusCode.OK, """{"challenge":"abc","bits":-1}""")]
    [InlineData(HttpStatusCode.OK, """{"challenge":"abc","bits":27}""")]
    [InlineData(HttpStatusCode.OK, """{"challenge":null,"bits":8}""")]
    [InlineData(HttpStatusCode.OK, """{"challenge":"a b","bits":8}""")]
    public async Task An_answer_that_is_not_a_challenge_is_never_worked_on_and_nothing_is_registered(HttpStatusCode status, string answer)
    {
        var receiver = new FakeUsageReceiver { ChallengeAnswer = (status, answer) };
        Assert.Null(await RegisterAsync(receiver));
        Assert.Equal(["/v1/pow-challenge"], Paths(receiver));
    }

    [Fact]
    public async Task A_refused_registration_is_tried_once_more_with_a_fresh_challenge()
    {
        var receiver = new FakeUsageReceiver { PowBits = 8 };
        receiver.RegistrationFailures.Enqueue(HttpStatusCode.BadRequest);
        Assert.NotNull(await RegisterAsync(receiver));
        Assert.Equal(["/v1/pow-challenge", "/v1/register", "/v1/pow-challenge", "/v1/register"], Paths(receiver));
        Assert.Equal(2, Registrations(receiver).Distinct().Count());

        var never = new FakeUsageReceiver { PowBits = 8 };
        for (var i = 0; i < 3; i++) never.RegistrationFailures.Enqueue(HttpStatusCode.BadRequest);
        Assert.Null(await RegisterAsync(never));
        Assert.Equal(2, Registrations(never).Count);
    }

    [Fact]
    public async Task A_challenge_that_expired_while_it_was_solved_is_replaced()
    {
        var receiver = new FakeUsageReceiver { PowBits = 8 };
        receiver.OnRegistration = number =>
        {
            if (number == 1) receiver.Now += 600; // the computer slept between the challenge and the registration
        };
        Assert.NotNull(await RegisterAsync(receiver));
        Assert.Equal(["pow-expired"], receiver.PowErrors);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)] // the network's registrations of the day are used up
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Other_refusals_wait_for_the_next_send(HttpStatusCode status)
    {
        var receiver = new FakeUsageReceiver { PowBits = 8 };
        receiver.RegistrationFailures.Enqueue(status);
        Assert.Null(await RegisterAsync(receiver));
        Assert.Single(Registrations(receiver));
    }

    [Fact]
    public async Task A_cancelled_registration_stops_the_work_and_registers_nothing()
    {
        using var closing = new CancellationTokenSource();
        var receiver = new FakeUsageReceiver { PowBits = ProofOfWork.MaxBits };
        var registration = RegisterAsync(receiver, closing.Token);
        await closing.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => registration);
        Assert.Empty(Registrations(receiver));
    }
}
