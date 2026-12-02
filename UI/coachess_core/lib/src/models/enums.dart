T enumFrom<T extends Enum>(List<T> values, Object? raw, T fallback) {
  if (raw == null) return fallback;
  final text = raw.toString().toLowerCase();
  for (final v in values) {
    if (v.name.toLowerCase() == text) return v;
  }
  return fallback;
}

T? enumOrNull<T extends Enum>(List<T> values, Object? raw) {
  if (raw == null) return null;
  final text = raw.toString().toLowerCase();
  for (final v in values) {
    if (v.name.toLowerCase() == text) return v;
  }
  return null;
}

enum VerificationStatus { pending, approved, rejected }

enum BookingStatus { pending, confirmed, cancelled, completed }

enum SessionFormat { videoCall, pgnAnalysis }

enum GroupSessionStatus { scheduled, completed, cancelled }

enum DifficultyLevel { beginner, intermediate, advanced, master }

enum GamePhase { opening, middlegame, endgame }

enum WeaknessTarget { none, opening, middlegame, endgame, tactics, timeTrouble }

enum PuzzleMode { recommended, daily, custom, survival, rush, club }

enum GameStatus { inProgress, finished, aborted }

enum GameResult { none, whiteWins, blackWins, draw }

enum GameEndReason { none, checkmate, resignation, timeout, stalemate, drawAgreement, insufficientMaterial, aborted }

enum AnalysisStatus { pending, completed, failed, notRequested }

enum TimeControlCategory { bullet, blitz, rapid, classical }

enum MatchmakingStatus { searching, matched, cancelled }

enum ChallengeStatus { pending, accepted, declined, cancelled }

enum FriendshipStatus { pending, accepted, declined }

enum ClubRole { member, admin }

enum TournamentStatus { draft, open, inProgress, completed, cancelled }

enum PaymentPurpose { trainingBooking, groupSession, tournament, subscription }

enum PaymentStatus { pending, succeeded, failed, refunded, partiallyRefunded, cancelled }

enum PayoutStatus { notApplicable, pending, paid }

enum RefundStatus { pending, succeeded, failed }

enum SubscriptionInterval { monthly, yearly }

enum SubscriptionStatus { pending, active, cancelled, expired }

enum NotificationType { booking, payment, verification, tournament, social, game, system, club }

enum FileCategory { avatar, coachDocument, clubLogo, postImage, thumbnail, courseImage, tournamentImage }

extension EnumLabels on Enum {
  String get label => switch (this) {
        VerificationStatus.pending || BookingStatus.pending || ChallengeStatus.pending || FriendshipStatus.pending || PaymentStatus.pending || SubscriptionStatus.pending || RefundStatus.pending || PayoutStatus.pending => 'Na čekanju',
        VerificationStatus.approved => 'Odobreno',
        VerificationStatus.rejected => 'Odbijeno',
        BookingStatus.confirmed => 'Potvrđeno',
        BookingStatus.cancelled || GroupSessionStatus.cancelled || ChallengeStatus.cancelled || TournamentStatus.cancelled || PaymentStatus.cancelled || SubscriptionStatus.cancelled => 'Otkazano',
        BookingStatus.completed || GroupSessionStatus.completed || TournamentStatus.completed => 'Završeno',
        SessionFormat.videoCall => 'Online video poziv',
        SessionFormat.pgnAnalysis => 'Asinhrona PGN analiza',
        GroupSessionStatus.scheduled => 'Zakazano',
        DifficultyLevel.beginner => 'Početnik',
        DifficultyLevel.intermediate => 'Srednji',
        DifficultyLevel.advanced => 'Napredni',
        DifficultyLevel.master => 'Majstorski',
        GamePhase.opening => 'Otvaranje',
        GamePhase.middlegame => 'Srednja igra',
        GamePhase.endgame => 'Završnica',
        WeaknessTarget.none => 'Bez ciljane slabosti',
        WeaknessTarget.opening => 'Slaba preciznost u otvaranju',
        WeaknessTarget.middlegame => 'Slaba preciznost u srednjoj igri',
        WeaknessTarget.endgame => 'Slaba preciznost u završnicama',
        WeaknessTarget.tactics => 'Slaba taktička uspješnost',
        WeaknessTarget.timeTrouble => 'Greške u vremenskoj oskudici',
        PuzzleMode.recommended => 'Preporučeno',
        PuzzleMode.daily => 'Zagonetka dana',
        PuzzleMode.custom => 'Custom Puzzles',
        PuzzleMode.survival => 'Puzzle Survival',
        PuzzleMode.rush => 'Puzzle Rush',
        PuzzleMode.club => 'Klupska zagonetka',
        GameStatus.inProgress => 'U toku',
        GameStatus.finished => 'Završena',
        GameStatus.aborted => 'Prekinuta',
        GameResult.none => '—',
        GameResult.whiteWins => '1-0',
        GameResult.blackWins => '0-1',
        GameResult.draw => '½-½',
        TimeControlCategory.bullet => 'Bullet',
        TimeControlCategory.blitz => 'Blitz',
        TimeControlCategory.rapid => 'Rapid',
        TimeControlCategory.classical => 'Klasični',
        MatchmakingStatus.searching => 'Traženje protivnika',
        MatchmakingStatus.matched => 'Protivnik pronađen',
        MatchmakingStatus.cancelled => 'Otkazano',
        ChallengeStatus.accepted || FriendshipStatus.accepted => 'Prihvaćeno',
        ChallengeStatus.declined || FriendshipStatus.declined => 'Odbijeno',
        ClubRole.member => 'Član',
        ClubRole.admin => 'Administrator kluba',
        TournamentStatus.draft => 'U pripremi',
        TournamentStatus.open => 'Otvoren',
        TournamentStatus.inProgress => 'U toku',
        PaymentPurpose.trainingBooking => 'Individualni trening',
        PaymentPurpose.groupSession => 'Grupna sesija',
        PaymentPurpose.tournament => 'Kotizacija',
        PaymentPurpose.subscription => 'Premium članarina',
        PaymentStatus.succeeded || RefundStatus.succeeded => 'Uspješno',
        PaymentStatus.failed || RefundStatus.failed => 'Neuspješno',
        PaymentStatus.refunded => 'Refundirano',
        PaymentStatus.partiallyRefunded => 'Djelimično refundirano',
        PayoutStatus.notApplicable => 'Nije primjenjivo',
        PayoutStatus.paid => 'Isplaćeno',
        SubscriptionInterval.monthly => 'Mjesečno',
        SubscriptionInterval.yearly => 'Godišnje',
        SubscriptionStatus.active => 'Aktivna',
        SubscriptionStatus.expired => 'Istekla',
        _ => name,
      };
}
