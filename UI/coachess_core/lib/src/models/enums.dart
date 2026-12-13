import '../i18n/i18n.dart';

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

enum GameEndReason { none, checkmate, resignation, timeout, stalemate, drawAgreement, insufficientMaterial, aborted, fiftyMoveRule }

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
        VerificationStatus.pending || BookingStatus.pending || ChallengeStatus.pending || FriendshipStatus.pending || PaymentStatus.pending || SubscriptionStatus.pending || RefundStatus.pending || PayoutStatus.pending => tr('Pending'),
        VerificationStatus.approved => tr('Approved'),
        VerificationStatus.rejected => tr('Declined'),
        BookingStatus.confirmed => tr('Confirmed'),
        BookingStatus.cancelled || GroupSessionStatus.cancelled || ChallengeStatus.cancelled || TournamentStatus.cancelled || PaymentStatus.cancelled || SubscriptionStatus.cancelled => tr('Cancelled'),
        BookingStatus.completed || GroupSessionStatus.completed || TournamentStatus.completed => tr('Completed'),
        SessionFormat.videoCall => tr('Online video call'),
        SessionFormat.pgnAnalysis => tr('Asynchronous PGN analysis'),
        GroupSessionStatus.scheduled => tr('Scheduled'),
        DifficultyLevel.beginner => tr('Beginner'),
        DifficultyLevel.intermediate => tr('Intermediate'),
        DifficultyLevel.advanced => tr('Advanced'),
        DifficultyLevel.master => tr('Master'),
        GamePhase.opening => tr('Opening'),
        GamePhase.middlegame => tr('Middlegame'),
        GamePhase.endgame => tr('Endgame'),
        WeaknessTarget.none => tr('No targeted weakness'),
        WeaknessTarget.opening => tr('Low accuracy in the opening'),
        WeaknessTarget.middlegame => tr('Low accuracy in the middlegame'),
        WeaknessTarget.endgame => tr('Low accuracy in endgames'),
        WeaknessTarget.tactics => tr('Weak tactical success rate'),
        WeaknessTarget.timeTrouble => tr('Mistakes in time trouble'),
        PuzzleMode.recommended => tr('Recommended'),
        PuzzleMode.daily => tr('Puzzle of the day'),
        PuzzleMode.custom => 'Custom Puzzles',
        PuzzleMode.survival => 'Puzzle Survival',
        PuzzleMode.rush => 'Puzzle Rush',
        PuzzleMode.club => tr('Club puzzle'),
        GameStatus.inProgress => tr('In progress'),
        GameStatus.finished => tr('Finished'),
        GameStatus.aborted => tr('Aborted'),
        GameResult.none => '—',
        GameResult.whiteWins => '1-0',
        GameResult.blackWins => '0-1',
        GameResult.draw => '½-½',
        GameEndReason.none => '—',
        GameEndReason.checkmate => tr('checkmate'),
        GameEndReason.resignation => tr('resignation'),
        GameEndReason.timeout => tr('time ran out'),
        GameEndReason.stalemate => tr('stalemate'),
        GameEndReason.drawAgreement => tr('draw by agreement'),
        GameEndReason.insufficientMaterial => tr('insufficient material'),
        GameEndReason.aborted => tr('aborted'),
        GameEndReason.fiftyMoveRule => tr('fifty-move rule'),
        TimeControlCategory.bullet => 'Bullet',
        TimeControlCategory.blitz => 'Blitz',
        TimeControlCategory.rapid => 'Rapid',
        TimeControlCategory.classical => tr('Classical'),
        MatchmakingStatus.searching => tr('Looking for an opponent'),
        MatchmakingStatus.matched => tr('Opponent found'),
        MatchmakingStatus.cancelled => tr('Cancelled'),
        ChallengeStatus.accepted || FriendshipStatus.accepted => tr('Accepted'),
        ChallengeStatus.declined || FriendshipStatus.declined => tr('Declined'),
        ClubRole.member => tr('Member'),
        ClubRole.admin => tr('Club admin'),
        TournamentStatus.draft => tr('Draft'),
        TournamentStatus.open => tr('Open|tournament status'),
        TournamentStatus.inProgress => tr('In progress'),
        PaymentPurpose.trainingBooking => tr('Private lesson'),
        PaymentPurpose.groupSession => tr('Group session'),
        PaymentPurpose.tournament => tr('Tournament entry fee'),
        PaymentPurpose.subscription => tr('Premium membership'),
        PaymentStatus.succeeded || RefundStatus.succeeded => tr('Succeeded'),
        PaymentStatus.failed || RefundStatus.failed => tr('Failed'),
        PaymentStatus.refunded => tr('Refunded'),
        PaymentStatus.partiallyRefunded => tr('Partially refunded'),
        PayoutStatus.notApplicable => tr('Not applicable'),
        PayoutStatus.paid => tr('Paid out'),
        SubscriptionInterval.monthly => tr('Monthly'),
        SubscriptionInterval.yearly => tr('Yearly'),
        SubscriptionStatus.active => tr('Active'),
        SubscriptionStatus.expired => tr('Expired'),
        _ => name,
      };
}
