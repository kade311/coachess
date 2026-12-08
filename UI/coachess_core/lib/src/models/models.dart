import 'enums.dart';

typedef Json = Map<String, dynamic>;

DateTime _date(Object? v) => DateTime.parse(v as String).toLocal();
DateTime? _dateOrNull(Object? v) => v == null ? null : DateTime.parse(v as String).toLocal();
double _double(Object? v) => (v as num?)?.toDouble() ?? 0;
int _int(Object? v) => (v as num?)?.toInt() ?? 0;
List<T> _list<T>(Object? v, T Function(Json) f) => (v as List? ?? const []).map((e) => f(e as Json)).toList();

class PagedResult<T> {
  PagedResult({required this.items, required this.totalCount, required this.page, required this.pageSize});

  factory PagedResult.fromJson(Json j, T Function(Json) f) =>
      PagedResult(items: _list(j['items'], f), totalCount: _int(j['totalCount']), page: _int(j['page']), pageSize: _int(j['pageSize']));

  final List<T> items;
  final int totalCount;
  final int page;
  final int pageSize;

  int get pageCount => pageSize == 0 ? 1 : ((totalCount + pageSize - 1) ~/ pageSize).clamp(1, 1 << 30);
}

class LookupItem {
  LookupItem(this.id, this.name);
  factory LookupItem.fromJson(Json j) => LookupItem(_int(j['id']), j['name'] as String);
  final int id;
  final String name;
}

class ActionAvailability {
  ActionAvailability(this.allowed, this.reason);
  factory ActionAvailability.fromJson(Json? j) => ActionAvailability(j?['allowed'] as bool? ?? false, j?['reason'] as String?);
  final bool allowed;
  final String? reason;
}

class UserDto {
  UserDto.fromJson(Json j)
      : id = _int(j['id']),
        firstName = j['firstName'] as String,
        lastName = j['lastName'] as String,
        username = j['username'] as String,
        email = j['email'] as String,
        phoneNumber = j['phoneNumber'] as String?,
        countryId = j['countryId'] as int?,
        countryName = j['countryName'] as String?,
        bio = j['bio'] as String?,
        rating = _int(j['rating']),
        puzzleRating = _int(j['puzzleRating']),
        profileImageId = j['profileImageId'] as int?,
        isActive = j['isActive'] as bool? ?? true,
        isPremium = j['isPremium'] as bool? ?? false,
        premiumUntil = _dateOrNull(j['premiumUntil']),
        coachProfileId = j['coachProfileId'] as int?,
        createdAt = _date(j['createdAt']),
        roles = (j['roles'] as List? ?? const []).cast<String>();

  final int id;
  final String firstName;
  final String lastName;
  final String username;
  final String email;
  final String? phoneNumber;
  final int? countryId;
  final String? countryName;
  final String? bio;
  final int rating;
  final int puzzleRating;
  final int? profileImageId;
  final bool isActive;
  final bool isPremium;
  final DateTime? premiumUntil;
  final int? coachProfileId;
  final DateTime createdAt;
  final List<String> roles;

  String get fullName => '$firstName $lastName';
  bool get isAdmin => roles.contains('Admin');
  bool get isCoach => roles.contains('Coach');
}

class AuthResponse {
  AuthResponse.fromJson(Json j)
      : token = j['token'] as String,
        user = UserDto.fromJson(j['user'] as Json);
  final String token;
  final UserDto user;
}

class PublicUser {
  PublicUser.fromJson(Json j)
      : id = _int(j['id']),
        username = j['username'] as String,
        fullName = j['fullName'] as String,
        rating = _int(j['rating']),
        profileImageId = j['profileImageId'] as int?,
        countryName = j['countryName'] as String?,
        isOnline = j['isOnline'] as bool? ?? false,
        currentActivity = j['currentActivity'] as String?;
  final int id;
  final String username;
  final String fullName;
  final int rating;
  final int? profileImageId;
  final String? countryName;
  final bool isOnline;
  final String? currentActivity;
}

class ReferenceItem {
  ReferenceItem.fromJson(Json j)
      : id = _int(j['id']),
        name = j['name'] as String,
        code = j['code'] as String?,
        description = j['description'] as String?,
        usageCount = _int(j['usageCount']);
  final int id;
  final String name;
  final String? code;
  final String? description;
  final int usageCount;
}

class TimeControl {
  TimeControl.fromJson(Json j)
      : id = _int(j['id']),
        name = j['name'] as String,
        category = enumFrom(TimeControlCategory.values, j['category'], TimeControlCategory.blitz),
        baseMinutes = _int(j['baseMinutes']),
        incrementSeconds = _int(j['incrementSeconds']),
        usageCount = _int(j['usageCount']);
  final int id;
  final String name;
  final TimeControlCategory category;
  final int baseMinutes;
  final int incrementSeconds;
  final int usageCount;
}

class SubscriptionPlan {
  SubscriptionPlan.fromJson(Json j)
      : id = _int(j['id']),
        name = j['name'] as String,
        interval = enumFrom(SubscriptionInterval.values, j['interval'], SubscriptionInterval.monthly),
        priceCents = _int(j['priceCents']),
        description = j['description'] as String?,
        isActive = j['isActive'] as bool? ?? true,
        usageCount = _int(j['usageCount']);
  final int id;
  final String name;
  final SubscriptionInterval interval;
  final int priceCents;
  final String? description;
  final bool isActive;
  final int usageCount;
}

class CoachListItem {
  CoachListItem.fromJson(Json j)
      : id = _int(j['id']),
        userId = _int(j['userId']),
        fullName = j['fullName'] as String,
        fideTitleCode = j['fideTitleCode'] as String?,
        fideTitleName = j['fideTitleName'] as String?,
        fideRating = _int(j['fideRating']),
        specializationName = j['specializationName'] as String,
        averageRating = _double(j['averageRating']),
        reviewCount = _int(j['reviewCount']),
        studentCount = _int(j['studentCount']),
        sessionPriceCents = _int(j['sessionPriceCents']),
        profileImageId = j['profileImageId'] as int?,
        countryName = j['countryName'] as String?;
  final int id;
  final int userId;
  final String fullName;
  final String? fideTitleCode;
  final String? fideTitleName;
  final int fideRating;
  final String specializationName;
  final double averageRating;
  final int reviewCount;
  final int studentCount;
  final int sessionPriceCents;
  final int? profileImageId;
  final String? countryName;
}

class CoachDetails extends CoachListItem {
  CoachDetails.fromJson(super.j)
      : fideId = j['fideId'] as String?,
        yearsExperience = _int(j['yearsExperience']),
        biography = j['biography'] as String,
        methodology = j['methodology'] as String?,
        competitiveExperience = j['competitiveExperience'] as String?,
        completedSessions = _int(j['completedSessions']),
        videoCount = _int(j['videoCount']),
        upcomingGroupSessions = _int(j['upcomingGroupSessions']),
        super.fromJson();
  final String? fideId;
  final int yearsExperience;
  final String biography;
  final String? methodology;
  final String? competitiveExperience;
  final int completedSessions;
  final int videoCount;
  final int upcomingGroupSessions;
}

class CoachDocument {
  CoachDocument.fromJson(Json j)
      : id = _int(j['id']),
        documentTypeName = j['documentTypeName'] as String,
        fileName = j['fileName'] as String,
        contentType = j['contentType'] as String,
        sizeBytes = _int(j['sizeBytes']),
        uploadedAt = _date(j['uploadedAt']);
  final int id;
  final String documentTypeName;
  final String fileName;
  final String contentType;
  final int sizeBytes;
  final DateTime uploadedAt;
}

class CoachVerificationItem {
  CoachVerificationItem.fromJson(Json j)
      : id = _int(j['id']),
        fullName = j['fullName'] as String,
        fideTitleCode = j['fideTitleCode'] as String?,
        fideRating = _int(j['fideRating']),
        status = enumFrom(VerificationStatus.values, j['status'], VerificationStatus.pending),
        submittedAt = _date(j['submittedAt']),
        profileImageId = j['profileImageId'] as int?;
  final int id;
  final String fullName;
  final String? fideTitleCode;
  final int fideRating;
  final VerificationStatus status;
  final DateTime submittedAt;
  final int? profileImageId;
}

class CoachVerificationDetails {
  CoachVerificationDetails.fromJson(Json j)
      : id = _int(j['id']),
        fullName = j['fullName'] as String,
        email = j['email'] as String,
        countryName = j['countryName'] as String?,
        fideTitleName = j['fideTitleName'] as String?,
        fideId = j['fideId'] as String?,
        fideRating = _int(j['fideRating']),
        yearsExperience = _int(j['yearsExperience']),
        specializationName = j['specializationName'] as String,
        biography = j['biography'] as String,
        methodology = j['methodology'] as String?,
        competitiveExperience = j['competitiveExperience'] as String?,
        status = enumFrom(VerificationStatus.values, j['status'], VerificationStatus.pending),
        submittedAt = _date(j['submittedAt']),
        reviewedAt = _dateOrNull(j['reviewedAt']),
        reviewedByName = j['reviewedByName'] as String?,
        rejectionReason = j['rejectionReason'] as String?,
        profileImageId = j['profileImageId'] as int?,
        documents = _list(j['documents'], CoachDocument.fromJson);
  final int id;
  final String fullName;
  final String email;
  final String? countryName;
  final String? fideTitleName;
  final String? fideId;
  final int fideRating;
  final int yearsExperience;
  final String specializationName;
  final String biography;
  final String? methodology;
  final String? competitiveExperience;
  final VerificationStatus status;
  final DateTime submittedAt;
  final DateTime? reviewedAt;
  final String? reviewedByName;
  final String? rejectionReason;
  final int? profileImageId;
  final List<CoachDocument> documents;
}

class CoachAvailability {
  CoachAvailability.fromJson(Json j)
      : id = _int(j['id']),
        dayOfWeek = enumFrom(DayOfWeekName.values, j['dayOfWeek'], DayOfWeekName.monday),
        startTime = j['startTime'] as String,
        endTime = j['endTime'] as String;
  final int id;
  final DayOfWeekName dayOfWeek;
  final String startTime;
  final String endTime;
}

enum DayOfWeekName { sunday, monday, tuesday, wednesday, thursday, friday, saturday }

class TimeSlot {
  TimeSlot.fromJson(Json j)
      : startsAt = _date(j['startsAt']),
        endsAt = _date(j['endsAt']),
        isAvailable = j['isAvailable'] as bool? ?? false;
  final DateTime startsAt;
  final DateTime endsAt;
  final bool isAvailable;
}

class Booking {
  Booking.fromJson(Json j)
      : id = _int(j['id']),
        coachProfileId = _int(j['coachProfileId']),
        coachName = j['coachName'] as String,
        coachTitleCode = j['coachTitleCode'] as String?,
        studentName = j['studentName'] as String,
        startsAt = _date(j['startsAt']),
        durationMinutes = _int(j['durationMinutes']),
        format = enumFrom(SessionFormat.values, j['format'], SessionFormat.videoCall),
        focus = j['focus'] as String?,
        pgnText = j['pgnText'] as String?,
        coachFeedback = j['coachFeedback'] as String?,
        priceCents = _int(j['priceCents']),
        status = enumFrom(BookingStatus.values, j['status'], BookingStatus.pending),
        isPaid = j['isPaid'] as bool? ?? false,
        cancellationReason = j['cancellationReason'] as String?,
        createdAt = _date(j['createdAt']),
        canCancel = j['canCancel'] as bool? ?? false,
        canReview = j['canReview'] as bool? ?? false;
  final int id;
  final int coachProfileId;
  final String coachName;
  final String? coachTitleCode;
  final String studentName;
  final DateTime startsAt;
  final int durationMinutes;
  final SessionFormat format;
  final String? focus;
  final String? pgnText;
  final String? coachFeedback;
  final int priceCents;
  final BookingStatus status;
  final bool isPaid;
  final String? cancellationReason;
  final DateTime createdAt;
  final bool canCancel;
  final bool canReview;
}

class GroupSession {
  GroupSession.fromJson(Json j)
      : id = _int(j['id']),
        coachProfileId = _int(j['coachProfileId']),
        coachName = j['coachName'] as String,
        coachTitleCode = j['coachTitleCode'] as String?,
        title = j['title'] as String,
        description = j['description'] as String?,
        level = enumFrom(DifficultyLevel.values, j['level'], DifficultyLevel.beginner),
        startsAt = _date(j['startsAt']),
        durationMinutes = _int(j['durationMinutes']),
        capacity = _int(j['capacity']),
        takenSeats = _int(j['takenSeats']),
        remainingSeats = _int(j['remainingSeats']),
        pricePerSeatCents = _int(j['pricePerSeatCents']),
        status = enumFrom(GroupSessionStatus.values, j['status'], GroupSessionStatus.scheduled),
        myEnrollmentStatus = enumOrNull(BookingStatus.values, j['myEnrollmentStatus']),
        myEnrollmentId = j['myEnrollmentId'] as int?,
        isPaid = j['isPaid'] as bool? ?? false;
  final int id;
  final int coachProfileId;
  final String coachName;
  final String? coachTitleCode;
  final String title;
  final String? description;
  final DifficultyLevel level;
  final DateTime startsAt;
  final int durationMinutes;
  final int capacity;
  final int takenSeats;
  final int remainingSeats;
  final int pricePerSeatCents;
  final GroupSessionStatus status;
  final BookingStatus? myEnrollmentStatus;
  final int? myEnrollmentId;
  final bool isPaid;
}

class Enrollment {
  Enrollment.fromJson(Json j)
      : id = _int(j['id']),
        groupSessionId = _int(j['groupSessionId']),
        sessionTitle = j['sessionTitle'] as String,
        coachName = j['coachName'] as String,
        startsAt = _date(j['startsAt']),
        status = enumFrom(BookingStatus.values, j['status'], BookingStatus.pending),
        isPaid = j['isPaid'] as bool? ?? false,
        priceCents = _int(j['priceCents']);
  final int id;
  final int groupSessionId;
  final String sessionTitle;
  final String coachName;
  final DateTime startsAt;
  final BookingStatus status;
  final bool isPaid;
  final int priceCents;
}

class Review {
  Review.fromJson(Json j)
      : id = _int(j['id']),
        authorName = j['authorName'] as String,
        authorImageId = j['authorImageId'] as int?,
        rating = _int(j['rating']),
        comment = j['comment'] as String,
        createdAt = _date(j['createdAt']);
  final int id;
  final String authorName;
  final int? authorImageId;
  final int rating;
  final String comment;
  final DateTime createdAt;
}

class ReviewSummary {
  ReviewSummary.fromJson(Json j)
      : averageRating = _double(j['averageRating']),
        totalCount = _int(j['totalCount']),
        canReview = ActionAvailability.fromJson(j['canReview'] as Json?),
        reviews = PagedResult.fromJson(j['reviews'] as Json, Review.fromJson);
  final double averageRating;
  final int totalCount;
  final ActionAvailability canReview;
  final PagedResult<Review> reviews;
}

class VideoGuide {
  VideoGuide.fromJson(Json j)
      : id = _int(j['id']),
        title = j['title'] as String,
        description = j['description'] as String?,
        contentCategoryId = _int(j['contentCategoryId']),
        categoryName = j['categoryName'] as String,
        coachProfileId = j['coachProfileId'] as int?,
        authorName = j['authorName'] as String,
        durationMinutes = _int(j['durationMinutes']),
        isPremium = j['isPremium'] as bool? ?? false,
        isLocked = j['isLocked'] as bool? ?? false,
        videoUrl = j['videoUrl'] as String?,
        thumbnailFileId = j['thumbnailFileId'] as int?,
        puzzleThemeId = j['puzzleThemeId'] as int?,
        puzzleThemeName = j['puzzleThemeName'] as String?,
        phase = enumOrNull(GamePhase.values, j['phase']),
        isActive = j['isActive'] as bool? ?? true,
        viewCount = _int(j['viewCount']);
  final int id;
  final String title;
  final String? description;
  final int contentCategoryId;
  final String categoryName;
  final int? coachProfileId;
  final String authorName;
  final int durationMinutes;
  final bool isPremium;
  final bool isLocked;
  final String? videoUrl;
  final int? thumbnailFileId;
  final int? puzzleThemeId;
  final String? puzzleThemeName;
  final GamePhase? phase;
  final bool isActive;
  final int viewCount;
}

class Course {
  Course.fromJson(Json j)
      : id = _int(j['id']),
        title = j['title'] as String,
        description = j['description'] as String?,
        contentCategoryId = _int(j['contentCategoryId']),
        categoryName = j['categoryName'] as String,
        level = enumFrom(DifficultyLevel.values, j['level'], DifficultyLevel.beginner),
        isPremium = j['isPremium'] as bool? ?? false,
        isLocked = j['isLocked'] as bool? ?? false,
        authorName = j['authorName'] as String,
        imageFileId = j['imageFileId'] as int?,
        lessonCount = _int(j['lessonCount']),
        completedLessons = _int(j['completedLessons']),
        puzzleThemeId = j['puzzleThemeId'] as int?,
        phase = enumOrNull(GamePhase.values, j['phase']),
        isActive = j['isActive'] as bool? ?? true,
        lessons = _list(j['lessons'], CourseLesson.fromJson);
  final int id;
  final String title;
  final String? description;
  final int contentCategoryId;
  final String categoryName;
  final DifficultyLevel level;
  final bool isPremium;
  final bool isLocked;
  final String authorName;
  final int? imageFileId;
  final int lessonCount;
  final int completedLessons;
  final int? puzzleThemeId;
  final GamePhase? phase;
  final bool isActive;
  final List<CourseLesson> lessons;

  double get progress => lessonCount == 0 ? 0 : completedLessons / lessonCount;
}

class CourseLesson {
  CourseLesson.fromJson(Json j)
      : id = _int(j['id']),
        orderNo = _int(j['orderNo']),
        title = j['title'] as String,
        content = j['content'] as String?,
        fen = j['fen'] as String?,
        isCompleted = j['isCompleted'] as bool? ?? false;
  final int id;
  final int orderNo;
  final String title;
  final String? content;
  final String? fen;
  final bool isCompleted;
}

class Puzzle {
  Puzzle.fromJson(Json j)
      : id = _int(j['id']),
        title = j['title'] as String,
        fen = j['fen'] as String,
        rating = _int(j['rating']),
        puzzleThemeId = _int(j['puzzleThemeId']),
        themeName = j['themeName'] as String,
        phase = enumFrom(GamePhase.values, j['phase'], GamePhase.middlegame),
        targetWeakness = enumFrom(WeaknessTarget.values, j['targetWeakness'], WeaknessTarget.none),
        isActive = j['isActive'] as bool? ?? true,
        attemptCount = _int(j['attemptCount']),
        successRate = _double(j['successRate']),
        clubName = j['clubName'] as String?,
        goal = j['goal'] as String? ?? '',
        solutionMoves = (j['solutionMoves'] as List? ?? const []).cast<String>(),
        clubId = j['clubId'] as int?;
  final int id;
  final String title;
  final String fen;
  final int rating;
  final int puzzleThemeId;
  final String themeName;
  final GamePhase phase;
  final WeaknessTarget targetWeakness;
  final bool isActive;
  final int attemptCount;
  final double successRate;
  final String? clubName;
  final String goal;
  final List<String> solutionMoves;
  final int? clubId;
}

class PuzzleAttemptResult {
  PuzzleAttemptResult.fromJson(Json j)
      : solved = j['solved'] as bool? ?? false,
        ratingBefore = _int(j['ratingBefore']),
        ratingAfter = _int(j['ratingAfter']),
        ratingChange = _int(j['ratingChange']),
        currentStreakDays = _int(j['currentStreakDays']),
        remainingFreeAttemptsToday = _int(j['remainingFreeAttemptsToday']);
  final bool solved;
  final int ratingBefore;
  final int ratingAfter;
  final int ratingChange;
  final int currentStreakDays;
  final int remainingFreeAttemptsToday;
}

class ThemeAccuracy {
  ThemeAccuracy.fromJson(Json j)
      : themeName = j['themeName'] as String,
        attempts = _int(j['attempts']),
        accuracy = _double(j['accuracy']);
  final String themeName;
  final int attempts;
  final double accuracy;
}

class PuzzleStats {
  PuzzleStats.fromJson(Json j)
      : puzzleRating = _int(j['puzzleRating']),
        currentStreakDays = _int(j['currentStreakDays']),
        bestStreakDays = _int(j['bestStreakDays']),
        solvedToday = _int(j['solvedToday']),
        remainingFreeAttemptsToday = _int(j['remainingFreeAttemptsToday']),
        isPremium = j['isPremium'] as bool? ?? false,
        totalSolved = _int(j['totalSolved']),
        overallAccuracy = _double(j['overallAccuracy']),
        themes = _list(j['themes'], ThemeAccuracy.fromJson);
  final int puzzleRating;
  final int currentStreakDays;
  final int bestStreakDays;
  final int solvedToday;
  final int remainingFreeAttemptsToday;
  final bool isPremium;
  final int totalSolved;
  final double overallAccuracy;
  final List<ThemeAccuracy> themes;
}

class FeatureContribution {
  FeatureContribution.fromJson(Json j)
      : feature = j['feature'] as String,
        label = j['label'] as String,
        value = _double(j['value']),
        contribution = _double(j['contribution']);
  final String feature;
  final String label;
  final double value;
  final double contribution;
}

class RecommendedPuzzle {
  RecommendedPuzzle.fromJson(Json j)
      : recommendationLogId = _int(j['recommendationLogId']),
        puzzle = Puzzle.fromJson(j['puzzle'] as Json),
        score = _double(j['score']),
        predictedSuccess = _double(j['predictedSuccess']),
        expectedRatingGain = _int(j['expectedRatingGain']),
        headline = j['headline'] as String,
        reasons = (j['reasons'] as List? ?? const []).cast<String>(),
        contributions = _list(j['contributions'], FeatureContribution.fromJson),
        modelVersion = j['modelVersion'] as int?,
        isColdStart = j['isColdStart'] as bool? ?? false;
  final int recommendationLogId;
  final Puzzle puzzle;
  final double score;
  final double predictedSuccess;
  final int expectedRatingGain;
  final String headline;
  final List<String> reasons;
  final List<FeatureContribution> contributions;
  final int? modelVersion;
  final bool isColdStart;
}

class RecommendedContent {
  RecommendedContent.fromJson(Json j)
      : contentType = j['contentType'] as String,
        id = _int(j['id']),
        title = j['title'] as String,
        categoryName = j['categoryName'] as String,
        isPremium = j['isPremium'] as bool? ?? false,
        isLocked = j['isLocked'] as bool? ?? false,
        imageFileId = j['imageFileId'] as int?,
        score = _double(j['score']),
        reason = j['reason'] as String;
  final String contentType;
  final int id;
  final String title;
  final String categoryName;
  final bool isPremium;
  final bool isLocked;
  final int? imageFileId;
  final double score;
  final String reason;
}

class WeaknessItem {
  WeaknessItem.fromJson(Json j)
      : area = j['area'] as String,
        predictedSuccess = _double(j['predictedSuccess']),
        observedAccuracy = _double(j['observedAccuracy']),
        severity = _double(j['severity']),
        explanation = j['explanation'] as String;
  final String area;
  final double predictedSuccess;
  final double observedAccuracy;
  final double severity;
  final String explanation;
}

class FeatureImportance {
  FeatureImportance.fromJson(Json j)
      : feature = j['feature'] as String,
        label = j['label'] as String,
        aucDrop = _double(j['aucDrop']);
  final String feature;
  final String label;
  final double aucDrop;
}

class RecommenderModel {
  RecommenderModel.fromJson(Json j)
      : id = _int(j['id']),
        version = _int(j['version']),
        algorithm = j['algorithm'] as String,
        trainedAt = _date(j['trainedAt']),
        trainingSamples = _int(j['trainingSamples']),
        testSamples = _int(j['testSamples']),
        auc = _double(j['auc']),
        accuracy = _double(j['accuracy']),
        f1Score = _double(j['f1Score']),
        logLoss = _double(j['logLoss']),
        baselineAuc = _double(j['baselineAuc']),
        isActive = j['isActive'] as bool? ?? false,
        featureImportance = _list(j['featureImportance'], FeatureImportance.fromJson);
  final int id;
  final int version;
  final String algorithm;
  final DateTime trainedAt;
  final int trainingSamples;
  final int testSamples;
  final double auc;
  final double accuracy;
  final double f1Score;
  final double logLoss;
  final double baselineAuc;
  final bool isActive;
  final List<FeatureImportance> featureImportance;
}

class RecommenderStats {
  RecommenderStats.fromJson(Json j)
      : shown = _int(j['recommendationsShown']),
        attempted = _int(j['recommendationsAttempted']),
        acceptanceRate = _double(j['acceptanceRate']),
        solveRateOfRecommended = _double(j['solveRateOfRecommended']),
        solveRateOfOther = _double(j['solveRateOfOther']);
  final int shown;
  final int attempted;
  final double acceptanceRate;
  final double solveRateOfRecommended;
  final double solveRateOfOther;
}

class Game {
  Game.fromJson(Json j)
      : id = _int(j['id']),
        whiteUserId = j['whiteUserId'] as int?,
        blackUserId = j['blackUserId'] as int?,
        whiteName = j['whiteName'] as String,
        blackName = j['blackName'] as String,
        whiteRating = j['whiteRating'] as int?,
        blackRating = j['blackRating'] as int?,
        timeControlName = j['timeControlName'] as String,
        baseMinutes = _int(j['baseMinutes']),
        incrementSeconds = _int(j['incrementSeconds']),
        isRated = j['isRated'] as bool? ?? false,
        isVsComputer = j['isVsComputer'] as bool? ?? false,
        moves = (j['moves'] as List? ?? const []).cast<String>(),
        whiteTimeMs = _int(j['whiteTimeMs']),
        blackTimeMs = _int(j['blackTimeMs']),
        lastMoveAt = _dateOrNull(j['lastMoveAt']),
        status = enumFrom(GameStatus.values, j['status'], GameStatus.inProgress),
        result = enumFrom(GameResult.values, j['result'], GameResult.none),
        endReason = enumFrom(GameEndReason.values, j['endReason'], GameEndReason.none),
        whiteRatingChange = j['whiteRatingChange'] as int?,
        blackRatingChange = j['blackRatingChange'] as int?,
        analysisStatus = enumFrom(AnalysisStatus.values, j['analysisStatus'], AnalysisStatus.notRequested),
        serverTime = _date(j['serverTime']);
  final int id;
  final int? whiteUserId;
  final int? blackUserId;
  final String whiteName;
  final String blackName;
  final int? whiteRating;
  final int? blackRating;
  final String timeControlName;
  final int baseMinutes;
  final int incrementSeconds;
  final bool isRated;
  final bool isVsComputer;
  final List<String> moves;
  final int whiteTimeMs;
  final int blackTimeMs;
  final DateTime? lastMoveAt;
  final GameStatus status;
  final GameResult result;
  final GameEndReason endReason;
  final int? whiteRatingChange;
  final int? blackRatingChange;
  final AnalysisStatus analysisStatus;
  final DateTime serverTime;
}

class GameListItem {
  GameListItem.fromJson(Json j)
      : id = _int(j['id']),
        opponentName = j['opponentName'] as String,
        myColor = j['myColor'] as String,
        timeControlName = j['timeControlName'] as String,
        status = enumFrom(GameStatus.values, j['status'], GameStatus.finished),
        outcome = j['outcome'] as String,
        ratingChange = j['ratingChange'] as int?,
        analysisStatus = enumFrom(AnalysisStatus.values, j['analysisStatus'], AnalysisStatus.notRequested),
        startedAt = _date(j['startedAt']);
  final int id;
  final String opponentName;
  final String myColor;
  final String timeControlName;
  final GameStatus status;
  final String outcome;
  final int? ratingChange;
  final AnalysisStatus analysisStatus;
  final DateTime startedAt;
}

class GameAnalysis {
  GameAnalysis.fromJson(Json j)
      : overallAccuracy = (j['overallAccuracy'] as num?)?.toDouble(),
        openingAccuracy = (j['openingAccuracy'] as num?)?.toDouble(),
        middlegameAccuracy = (j['middlegameAccuracy'] as num?)?.toDouble(),
        endgameAccuracy = (j['endgameAccuracy'] as num?)?.toDouble(),
        rookEndgameAccuracy = (j['rookEndgameAccuracy'] as num?)?.toDouble(),
        openingBlunders = _int(j['openingBlunders']),
        middlegameBlunders = _int(j['middlegameBlunders']),
        endgameBlunders = _int(j['endgameBlunders']),
        timeTroubleBlunders = _int(j['timeTroubleBlunders']),
        movesAnalyzed = _int(j['movesAnalyzed']);
  final double? overallAccuracy;
  final double? openingAccuracy;
  final double? middlegameAccuracy;
  final double? endgameAccuracy;
  final double? rookEndgameAccuracy;
  final int openingBlunders;
  final int middlegameBlunders;
  final int endgameBlunders;
  final int timeTroubleBlunders;
  final int movesAnalyzed;
}

class MatchmakingTicket {
  MatchmakingTicket.fromJson(Json j)
      : id = _int(j['id']),
        status = enumFrom(MatchmakingStatus.values, j['status'], MatchmakingStatus.searching),
        timeControlName = j['timeControlName'] as String,
        ratingRangeMin = _int(j['ratingRangeMin']),
        ratingRangeMax = _int(j['ratingRangeMax']),
        waitingSeconds = _int(j['waitingSeconds']),
        gameId = j['gameId'] as int?;
  final int id;
  final MatchmakingStatus status;
  final String timeControlName;
  final int ratingRangeMin;
  final int ratingRangeMax;
  final int waitingSeconds;
  final int? gameId;
}

class Friend {
  Friend.fromJson(Json j)
      : friendshipId = _int(j['friendshipId']),
        user = PublicUser.fromJson(j['user'] as Json),
        status = enumFrom(FriendshipStatus.values, j['status'], FriendshipStatus.pending),
        isIncoming = j['isIncoming'] as bool? ?? false;
  final int friendshipId;
  final PublicUser user;
  final FriendshipStatus status;
  final bool isIncoming;
}

class UserLookup {
  UserLookup.fromJson(Json j)
      : user = PublicUser.fromJson(j['user'] as Json),
        friendshipStatus = enumOrNull(FriendshipStatus.values, j['friendshipStatus']),
        canSendRequest = j['canSendRequest'] as bool? ?? false;
  final PublicUser user;
  final FriendshipStatus? friendshipStatus;
  final bool canSendRequest;
}

class Challenge {
  Challenge.fromJson(Json j)
      : id = _int(j['id']),
        challenger = PublicUser.fromJson(j['challenger'] as Json),
        challenged = PublicUser.fromJson(j['challenged'] as Json),
        timeControlName = j['timeControlName'] as String,
        status = enumFrom(ChallengeStatus.values, j['status'], ChallengeStatus.pending),
        isIncoming = j['isIncoming'] as bool? ?? false,
        gameId = j['gameId'] as int?,
        createdAt = _date(j['createdAt']);
  final int id;
  final PublicUser challenger;
  final PublicUser challenged;
  final String timeControlName;
  final ChallengeStatus status;
  final bool isIncoming;
  final int? gameId;
  final DateTime createdAt;
}

class Message {
  Message.fromJson(Json j)
      : id = _int(j['id']),
        content = j['content'] as String,
        sentAt = _date(j['sentAt']),
        isMine = j['isMine'] as bool? ?? false;
  final int id;
  final String content;
  final DateTime sentAt;
  final bool isMine;
}

class Club {
  Club.fromJson(Json j)
      : id = _int(j['id']),
        name = j['name'] as String,
        description = j['description'] as String?,
        countryName = j['countryName'] as String?,
        countryId = j['countryId'] as int?,
        logoFileId = j['logoFileId'] as int?,
        memberCount = _int(j['memberCount']),
        onlineMembers = _int(j['onlineMembers']),
        isMember = j['isMember'] as bool? ?? false,
        myRole = enumOrNull(ClubRole.values, j['myRole']),
        inviteCode = j['inviteCode'] as String?,
        ownerName = j['ownerName'] as String;
  final int id;
  final String name;
  final String? description;
  final String? countryName;
  final int? countryId;
  final int? logoFileId;
  final int memberCount;
  final int onlineMembers;
  final bool isMember;
  final ClubRole? myRole;
  final String? inviteCode;
  final String ownerName;
}

class ClubMember {
  ClubMember.fromJson(Json j)
      : position = _int(j['position']),
        user = PublicUser.fromJson(j['user'] as Json),
        fideTitleCode = j['fideTitleCode'] as String?,
        role = enumFrom(ClubRole.values, j['role'], ClubRole.member),
        isMe = j['isMe'] as bool? ?? false;
  final int position;
  final PublicUser user;
  final String? fideTitleCode;
  final ClubRole role;
  final bool isMe;
}

class ClubPost {
  ClubPost.fromJson(Json j)
      : id = _int(j['id']),
        title = j['title'] as String,
        content = j['content'] as String,
        imageFileId = j['imageFileId'] as int?,
        authorName = j['authorName'] as String,
        createdAt = _date(j['createdAt']),
        commentCount = _int(j['commentCount']);
  final int id;
  final String title;
  final String content;
  final int? imageFileId;
  final String authorName;
  final DateTime createdAt;
  final int commentCount;
}

class Comment {
  Comment.fromJson(Json j)
      : id = _int(j['id']),
        authorName = j['authorName'] as String,
        authorImageId = j['authorImageId'] as int?,
        content = j['content'] as String,
        createdAt = _date(j['createdAt']);
  final int id;
  final String authorName;
  final int? authorImageId;
  final String content;
  final DateTime createdAt;
}

class ClubEvent {
  ClubEvent.fromJson(Json j)
      : id = _int(j['id']),
        title = j['title'] as String,
        description = j['description'] as String?,
        startsAt = _date(j['startsAt']),
        location = j['location'] as String?,
        capacity = j['capacity'] as int?,
        registeredCount = _int(j['registeredCount']),
        isRegistered = j['isRegistered'] as bool? ?? false;
  final int id;
  final String title;
  final String? description;
  final DateTime startsAt;
  final String? location;
  final int? capacity;
  final int registeredCount;
  final bool isRegistered;
}

class Tournament {
  Tournament.fromJson(Json j)
      : id = _int(j['id']),
        name = j['name'] as String,
        description = j['description'] as String?,
        tournamentFormatId = _int(j['tournamentFormatId']),
        formatName = j['formatName'] as String,
        timeControlId = _int(j['timeControlId']),
        timeControlName = j['timeControlName'] as String,
        rounds = _int(j['rounds']),
        maxPlayers = _int(j['maxPlayers']),
        registeredPlayers = _int(j['registeredPlayers']),
        freeSpots = _int(j['freeSpots']),
        entryFeeCents = _int(j['entryFeeCents']),
        prizeFundCents = _int(j['prizeFundCents']),
        estimatedRevenueCents = _int(j['estimatedRevenueCents']),
        startsAt = _date(j['startsAt']),
        registrationDeadline = _date(j['registrationDeadline']),
        status = enumFrom(TournamentStatus.values, j['status'], TournamentStatus.draft),
        isPremiumFreeEntry = j['isPremiumFreeEntry'] as bool? ?? false,
        imageFileId = j['imageFileId'] as int?,
        myRegistrationStatus = enumOrNull(BookingStatus.values, j['myRegistrationStatus']),
        myRegistrationId = j['myRegistrationId'] as int?,
        isPaid = j['isPaid'] as bool? ?? false,
        canRegister = ActionAvailability.fromJson(j['canRegister'] as Json?);
  final int id;
  final String name;
  final String? description;
  final int tournamentFormatId;
  final String formatName;
  final int timeControlId;
  final String timeControlName;
  final int rounds;
  final int maxPlayers;
  final int registeredPlayers;
  final int freeSpots;
  final int entryFeeCents;
  final int prizeFundCents;
  final int estimatedRevenueCents;
  final DateTime startsAt;
  final DateTime registrationDeadline;
  final TournamentStatus status;
  final bool isPremiumFreeEntry;
  final int? imageFileId;
  final BookingStatus? myRegistrationStatus;
  final int? myRegistrationId;
  final bool isPaid;
  final ActionAvailability canRegister;
}

class TournamentRegistration {
  TournamentRegistration.fromJson(Json j)
      : id = _int(j['id']),
        player = PublicUser.fromJson(j['player'] as Json),
        status = enumFrom(BookingStatus.values, j['status'], BookingStatus.pending),
        isPaid = j['isPaid'] as bool? ?? false,
        createdAt = _date(j['createdAt']);
  final int id;
  final PublicUser player;
  final BookingStatus status;
  final bool isPaid;
  final DateTime createdAt;
}

class TournamentReport {
  TournamentReport.fromJson(Json j)
      : from = _date(j['from']),
        to = _date(j['to']),
        generatedAt = _date(j['generatedAt']),
        tournamentCount = _int(j['tournamentCount']),
        totalPlayers = _int(j['totalPlayers']),
        totalRevenueCents = _int(j['totalRevenueCents']),
        totalPrizeFundCents = _int(j['totalPrizeFundCents']),
        rows = _list(j['rows'], TournamentReportRow.fromJson);
  final DateTime from;
  final DateTime to;
  final DateTime generatedAt;
  final int tournamentCount;
  final int totalPlayers;
  final int totalRevenueCents;
  final int totalPrizeFundCents;
  final List<TournamentReportRow> rows;
}

class TournamentReportRow {
  TournamentReportRow.fromJson(Json j)
      : name = j['name'] as String,
        formatName = j['formatName'] as String,
        timeControlName = j['timeControlName'] as String,
        startsAt = _date(j['startsAt']),
        status = enumFrom(TournamentStatus.values, j['status'], TournamentStatus.open),
        confirmedPlayers = _int(j['confirmedPlayers']),
        maxPlayers = _int(j['maxPlayers']),
        entryFeeCents = _int(j['entryFeeCents']),
        revenueCents = _int(j['revenueCents']),
        prizeFundCents = _int(j['prizeFundCents']);
  final String name;
  final String formatName;
  final String timeControlName;
  final DateTime startsAt;
  final TournamentStatus status;
  final int confirmedPlayers;
  final int maxPlayers;
  final int entryFeeCents;
  final int revenueCents;
  final int prizeFundCents;
}

class PaymentConfig {
  PaymentConfig.fromJson(Json j)
      : publishableKey = j['publishableKey'] as String,
        currency = j['currency'] as String;
  final String publishableKey;
  final String currency;
}

class PaymentIntent {
  PaymentIntent.fromJson(Json j)
      : paymentId = _int(j['paymentId']),
        clientSecret = j['clientSecret'] as String,
        amountCents = _int(j['amountCents']),
        currency = j['currency'] as String,
        description = j['description'] as String;
  final int paymentId;
  final String clientSecret;
  final int amountCents;
  final String currency;
  final String description;
}

class Payment {
  Payment.fromJson(Json j)
      : id = _int(j['id']),
        stripePaymentIntentId = j['stripePaymentIntentId'] as String,
        userName = j['userName'] as String,
        purpose = enumFrom(PaymentPurpose.values, j['purpose'], PaymentPurpose.trainingBooking),
        description = j['description'] as String,
        amountCents = _int(j['amountCents']),
        amountChargedCents = _int(j['amountChargedCents']),
        refundedAmountCents = _int(j['refundedAmountCents']),
        platformFeeCents = _int(j['platformFeeCents']),
        coachPayoutCents = _int(j['coachPayoutCents']),
        coachName = j['coachName'] as String?,
        payoutStatus = enumFrom(PayoutStatus.values, j['payoutStatus'], PayoutStatus.notApplicable),
        currency = j['currency'] as String,
        status = enumFrom(PaymentStatus.values, j['status'], PaymentStatus.pending),
        isPaid = j['isPaid'] as bool? ?? false,
        createdAt = _date(j['createdAt']),
        paidAt = _dateOrNull(j['paidAt']),
        canRefund = ActionAvailability.fromJson(j['canRefund'] as Json?),
        refunds = _list(j['refunds'], Refund.fromJson);
  final int id;
  final String stripePaymentIntentId;
  final String userName;
  final PaymentPurpose purpose;
  final String description;
  final int amountCents;
  final int amountChargedCents;
  final int refundedAmountCents;
  final int platformFeeCents;
  final int coachPayoutCents;
  final String? coachName;
  final PayoutStatus payoutStatus;
  final String currency;
  final PaymentStatus status;
  final bool isPaid;
  final DateTime createdAt;
  final DateTime? paidAt;
  final ActionAvailability canRefund;
  final List<Refund> refunds;
}

class Refund {
  Refund.fromJson(Json j)
      : id = _int(j['id']),
        amountCents = _int(j['amountCents']),
        reason = j['reason'] as String,
        status = enumFrom(RefundStatus.values, j['status'], RefundStatus.pending),
        processedByName = j['processedByName'] as String?,
        createdAt = _date(j['createdAt']);
  final int id;
  final int amountCents;
  final String reason;
  final RefundStatus status;
  final String? processedByName;
  final DateTime createdAt;
}

class FinanceSummary {
  FinanceSummary.fromJson(Json j)
      : grossLast30DaysCents = _int(j['grossLast30DaysCents']),
        pendingPayoutsCents = _int(j['pendingPayoutsCents']),
        netCommissionLast30DaysCents = _int(j['netCommissionLast30DaysCents']),
        refundedLast30DaysCents = _int(j['refundedLast30DaysCents']),
        transactionsLast30Days = _int(j['transactionsLast30Days']);
  final int grossLast30DaysCents;
  final int pendingPayoutsCents;
  final int netCommissionLast30DaysCents;
  final int refundedLast30DaysCents;
  final int transactionsLast30Days;
}

class FinanceReport {
  FinanceReport.fromJson(Json j)
      : from = _date(j['from']),
        to = _date(j['to']),
        generatedAt = _date(j['generatedAt']),
        grossCents = _int(j['grossCents']),
        refundedCents = _int(j['refundedCents']),
        platformFeeCents = _int(j['platformFeeCents']),
        coachPayoutCents = _int(j['coachPayoutCents']),
        byPurpose = _list(j['byPurpose'], (e) => (
              purpose: enumFrom(PaymentPurpose.values, e['purpose'], PaymentPurpose.trainingBooking),
              count: _int(e['count']),
              grossCents: _int(e['grossCents']),
              refundedCents: _int(e['refundedCents']),
              platformFeeCents: _int(e['platformFeeCents'])
            )),
        byCoach = _list(j['byCoach'], (e) => (
              coachName: e['coachName'] as String,
              sessions: _int(e['sessions']),
              payoutCents: _int(e['payoutCents']),
              pendingPayoutCents: _int(e['pendingPayoutCents'])
            ));
  final DateTime from;
  final DateTime to;
  final DateTime generatedAt;
  final int grossCents;
  final int refundedCents;
  final int platformFeeCents;
  final int coachPayoutCents;
  final List<({PaymentPurpose purpose, int count, int grossCents, int refundedCents, int platformFeeCents})> byPurpose;
  final List<({String coachName, int sessions, int payoutCents, int pendingPayoutCents})> byCoach;
}

class Subscription {
  Subscription.fromJson(Json j)
      : id = _int(j['id']),
        planName = j['planName'] as String,
        interval = enumFrom(SubscriptionInterval.values, j['interval'], SubscriptionInterval.monthly),
        priceCents = _int(j['priceCents']),
        status = enumFrom(SubscriptionStatus.values, j['status'], SubscriptionStatus.pending),
        startsAt = _dateOrNull(j['startsAt']),
        endsAt = _dateOrNull(j['endsAt']),
        isPaid = j['isPaid'] as bool? ?? false;
  final int id;
  final String planName;
  final SubscriptionInterval interval;
  final int priceCents;
  final SubscriptionStatus status;
  final DateTime? startsAt;
  final DateTime? endsAt;
  final bool isPaid;
}

class AppNotification {
  AppNotification.fromJson(Json j)
      : id = _int(j['id']),
        title = j['title'] as String,
        message = j['message'] as String,
        type = enumFrom(NotificationType.values, j['type'], NotificationType.system),
        isRead = j['isRead'] as bool? ?? false,
        createdAt = _date(j['createdAt']);
  final int id;
  final String title;
  final String message;
  final NotificationType type;
  final bool isRead;
  final DateTime createdAt;
}

class Dashboard {
  Dashboard.fromJson(Json j)
      : activeUsers = _int(j['activeUsers']),
        verifiedCoaches = _int(j['verifiedCoaches']),
        monthlyRevenueCents = _int(j['monthlyRevenueCents']),
        activeTournaments = _int(j['activeTournaments']),
        pendingVerifications = _int(j['pendingVerifications']),
        activity = _list(j['activity'], (e) => (
              period: e['period'] as String,
              newUsers: _int(e['newUsers']),
              puzzleAttempts: _int(e['puzzleAttempts']),
              gamesPlayed: _int(e['gamesPlayed']),
              revenueCents: _int(e['revenueCents'])
            )),
        pendingCoaches = _list(j['pendingCoaches'], CoachVerificationItem.fromJson),
        latestTransactions = _list(j['latestTransactions'], Payment.fromJson);
  final int activeUsers;
  final int verifiedCoaches;
  final int monthlyRevenueCents;
  final int activeTournaments;
  final int pendingVerifications;
  final List<({String period, int newUsers, int puzzleAttempts, int gamesPlayed, int revenueCents})> activity;
  final List<CoachVerificationItem> pendingCoaches;
  final List<Payment> latestTransactions;
}

class ContentStats {
  ContentStats.fromJson(Json j)
      : activePuzzles = _int(j['activePuzzles']),
        totalAttempts30Days = _int(j['totalAttempts30Days']),
        averageSuccessRate = _double(j['averageSuccessRate']),
        activeVideos = _int(j['activeVideos']),
        activeCourses = _int(j['activeCourses']),
        lessonCompletions30Days = _int(j['lessonCompletions30Days']),
        themeStats = _list(j['themeStats'], ThemeAccuracy.fromJson);
  final int activePuzzles;
  final int totalAttempts30Days;
  final double averageSuccessRate;
  final int activeVideos;
  final int activeCourses;
  final int lessonCompletions30Days;
  final List<ThemeAccuracy> themeStats;
}

class UploadedFile {
  UploadedFile.fromJson(Json j)
      : id = _int(j['id']),
        fileName = j['fileName'] as String;
  final int id;
  final String fileName;
}
