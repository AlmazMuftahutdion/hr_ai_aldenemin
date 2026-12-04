-- MySQL dump 10.13  Distrib 8.0.46, for Linux (x86_64)
--
-- Host: localhost    Database: hr_ai_commercial
-- ------------------------------------------------------
-- Server version	8.0.46

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8mb4 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `applications`
--

DROP TABLE IF EXISTS `applications`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `applications` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `vacancy_identifier` int NOT NULL,
  `candidate_identifier` int NOT NULL,
  `status` enum('new','review','interview','offer','hired','rejected') CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'new',
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  UNIQUE KEY `uq_application` (`vacancy_identifier`,`candidate_identifier`),
  KEY `candidate_identifier` (`candidate_identifier`),
  CONSTRAINT `applications_ibfk_1` FOREIGN KEY (`vacancy_identifier`) REFERENCES `vacancies` (`identifier`) ON DELETE CASCADE,
  CONSTRAINT `applications_ibfk_2` FOREIGN KEY (`candidate_identifier`) REFERENCES `candidates` (`identifier`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `applications`
--

LOCK TABLES `applications` WRITE;
/*!40000 ALTER TABLE `applications` DISABLE KEYS */;
/*!40000 ALTER TABLE `applications` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `candidate_skills`
--

DROP TABLE IF EXISTS `candidate_skills`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `candidate_skills` (
  `candidate_identifier` int NOT NULL,
  `skill_identifier` int NOT NULL,
  `evidence` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  PRIMARY KEY (`candidate_identifier`,`skill_identifier`),
  KEY `skill_identifier` (`skill_identifier`),
  CONSTRAINT `candidate_skills_ibfk_1` FOREIGN KEY (`candidate_identifier`) REFERENCES `candidates` (`identifier`) ON DELETE CASCADE,
  CONSTRAINT `candidate_skills_ibfk_2` FOREIGN KEY (`skill_identifier`) REFERENCES `skills` (`identifier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `candidate_skills`
--

LOCK TABLES `candidate_skills` WRITE;
/*!40000 ALTER TABLE `candidate_skills` DISABLE KEYS */;
/*!40000 ALTER TABLE `candidate_skills` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `candidates`
--

DROP TABLE IF EXISTS `candidates`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `candidates` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `external_identifier` char(36) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `recruiter_note` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `user_identifier` int NOT NULL,
  `full_name` varchar(300) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `email` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `phone` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `location` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  UNIQUE KEY `external_identifier` (`external_identifier`),
  KEY `user_identifier` (`user_identifier`),
  CONSTRAINT `candidates_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `candidates`
--

LOCK TABLES `candidates` WRITE;
/*!40000 ALTER TABLE `candidates` DISABLE KEYS */;
/*!40000 ALTER TABLE `candidates` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `letters`
--

DROP TABLE IF EXISTS `letters`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `letters` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `candidate_identifier` int DEFAULT NULL,
  `application_identifier` int DEFAULT NULL,
  `template_identifier` int DEFAULT NULL,
  `user_identifier` int NOT NULL,
  `subject` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `content` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `status` enum('draft','approved','sent') CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'draft',
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  KEY `application_identifier` (`application_identifier`),
  KEY `candidate_identifier` (`candidate_identifier`),
  KEY `template_identifier` (`template_identifier`),
  KEY `user_identifier` (`user_identifier`),
  CONSTRAINT `letters_ibfk_1` FOREIGN KEY (`application_identifier`) REFERENCES `applications` (`identifier`) ON DELETE CASCADE,
  CONSTRAINT `letters_ibfk_2` FOREIGN KEY (`candidate_identifier`) REFERENCES `candidates` (`identifier`) ON DELETE CASCADE,
  CONSTRAINT `letters_ibfk_3` FOREIGN KEY (`template_identifier`) REFERENCES `templates` (`identifier`) ON DELETE SET NULL,
  CONSTRAINT `letters_ibfk_4` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `letters`
--

LOCK TABLES `letters` WRITE;
/*!40000 ALTER TABLE `letters` DISABLE KEYS */;
/*!40000 ALTER TABLE `letters` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `notes`
--

DROP TABLE IF EXISTS `notes`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `notes` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `user_identifier` int NOT NULL,
  `vacancy_identifier` int DEFAULT NULL,
  `application_identifier` int DEFAULT NULL,
  `content` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  KEY `user_identifier` (`user_identifier`),
  KEY `vacancy_identifier` (`vacancy_identifier`),
  KEY `application_identifier` (`application_identifier`),
  CONSTRAINT `notes_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`),
  CONSTRAINT `notes_ibfk_2` FOREIGN KEY (`vacancy_identifier`) REFERENCES `vacancies` (`identifier`),
  CONSTRAINT `notes_ibfk_3` FOREIGN KEY (`application_identifier`) REFERENCES `applications` (`identifier`),
  CONSTRAINT `notes_chk_1` CHECK ((((`vacancy_identifier` is not null) and (`application_identifier` is null)) or ((`vacancy_identifier` is null) and (`application_identifier` is not null))))
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `notes`
--

LOCK TABLES `notes` WRITE;
/*!40000 ALTER TABLE `notes` DISABLE KEYS */;
/*!40000 ALTER TABLE `notes` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `payments`
--

DROP TABLE IF EXISTS `payments`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `payments` (
  `payment_key` char(36) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `user_identifier` int NOT NULL,
  `provider_payment_identifier` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `amount` decimal(10,2) NOT NULL DEFAULT '99.00',
  `currency` char(3) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'RUB',
  `status` enum('pending','succeeded','canceled') CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'pending',
  `confirmation_url` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `paid_at` datetime DEFAULT NULL,
  PRIMARY KEY (`payment_key`),
  UNIQUE KEY `provider_payment_identifier` (`provider_payment_identifier`),
  KEY `payment_owner` (`user_identifier`,`status`),
  CONSTRAINT `payments_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `payments`
--

LOCK TABLES `payments` WRITE;
/*!40000 ALTER TABLE `payments` DISABLE KEYS */;
/*!40000 ALTER TABLE `payments` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `reports`
--

DROP TABLE IF EXISTS `reports`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `reports` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `vacancy_identifier` int NOT NULL,
  `model_name` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `model_version` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `summary` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `report_data` json NOT NULL,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  KEY `vacancy_identifier` (`vacancy_identifier`),
  CONSTRAINT `reports_ibfk_1` FOREIGN KEY (`vacancy_identifier`) REFERENCES `vacancies` (`identifier`) ON DELETE CASCADE
) ENGINE=InnoDB AUTO_INCREMENT=16 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `reports`
--

LOCK TABLES `reports` WRITE;
/*!40000 ALTER TABLE `reports` DISABLE KEYS */;
INSERT INTO `reports` VALUES (2,1,'hr-ai-lite',NULL,NULL,'{\"other\": [\"Образование - среднее профессиональное, квалификация повар, повар-технолог. Рассматриваем прием на работу, в том числе участника СВО.\"], \"skills\": [], \"preferred\": [], \"conditions\": [], \"requirements\": [\"Опыт работы не обязателен, но приветствуется.\"], \"responsibilities\": []}','2026-12-02 17:01:34'),(5,2,'hr-ai-lite',NULL,NULL,'{\"other\": [\"Образование среднее профессиональное, квалификация связист, электрослесарь.\", \"Опыт работы не обязателен, но приветствуется. Умение работать в команде.\"], \"skills\": [], \"preferred\": [], \"conditions\": [], \"requirements\": [], \"responsibilities\": []}','2026-12-02 17:01:52'),(7,3,'hr-ai-lite',NULL,NULL,'{\"other\": [\"Образование среднее профессиональное, квалификация связист, электрослесарь.\", \"Опыт работы не обязателен, но приветствуется. Умение работать в команде.\"], \"skills\": [], \"preferred\": [], \"conditions\": [], \"requirements\": [], \"responsibilities\": []}','2026-12-02 17:02:04'),(11,5,'hr-ai-lite',NULL,NULL,'{\"other\": [\"Исполнительность, добросовестность, ответственность\"], \"skills\": [\"Русский C1 — свободный\"], \"preferred\": [], \"conditions\": [], \"requirements\": [], \"responsibilities\": []}','2026-12-02 17:02:39'),(15,4,'hr-ai-lite',NULL,NULL,'{\"other\": [\"Портал Работа в России\", \"Карточка вакансии\", \"Водитель пожарной машины\", \"Профессия входит в Справочник востребованных профессий\", \"Должностные обязанности\"], \"skills\": [], \"preferred\": [], \"conditions\": [], \"requirements\": [\"Опыт работы не обязателен, водительское удостоверение на управление транспортным средством категории \\\"С\\\". Образование среднее общее.\", \"График работы:\", \"2\", \"Луганская Народная Республика, Город Брянка, Железняка улица, 6\", \"+7(959) 104-06-47\"], \"responsibilities\": []}','2026-12-02 17:02:54');
/*!40000 ALTER TABLE `reports` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `resumes`
--

DROP TABLE IF EXISTS `resumes`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `resumes` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `candidate_identifier` int NOT NULL,
  `position` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `experience` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `education` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `resume_text` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `facts` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `source_url` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  KEY `candidate_identifier` (`candidate_identifier`),
  CONSTRAINT `resumes_ibfk_1` FOREIGN KEY (`candidate_identifier`) REFERENCES `candidates` (`identifier`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `resumes`
--

LOCK TABLES `resumes` WRITE;
/*!40000 ALTER TABLE `resumes` DISABLE KEYS */;
/*!40000 ALTER TABLE `resumes` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `roles`
--

DROP TABLE IF EXISTS `roles`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `roles` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `name` varchar(50) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `description` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  PRIMARY KEY (`identifier`),
  UNIQUE KEY `name` (`name`),
  CONSTRAINT `roles_chk_1` CHECK ((`name` = _utf8mb4'user'))
) ENGINE=InnoDB AUTO_INCREMENT=2 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `roles`
--

LOCK TABLES `roles` WRITE;
/*!40000 ALTER TABLE `roles` DISABLE KEYS */;
INSERT INTO `roles` VALUES (1,'user','Standard user');
/*!40000 ALTER TABLE `roles` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `sessions`
--

DROP TABLE IF EXISTS `sessions`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `sessions` (
  `token_hash` char(64) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `user_identifier` int NOT NULL,
  `expires_at` datetime NOT NULL,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`token_hash`),
  KEY `user_identifier` (`user_identifier`),
  KEY `session_expiry` (`expires_at`),
  CONSTRAINT `sessions_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `sessions`
--

LOCK TABLES `sessions` WRITE;
/*!40000 ALTER TABLE `sessions` DISABLE KEYS */;
/*!40000 ALTER TABLE `sessions` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `settings`
--

DROP TABLE IF EXISTS `settings`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `settings` (
  `user_identifier` int NOT NULL,
  `name` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `value` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  PRIMARY KEY (`user_identifier`,`name`),
  CONSTRAINT `settings_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `settings`
--

LOCK TABLES `settings` WRITE;
/*!40000 ALTER TABLE `settings` DISABLE KEYS */;
/*!40000 ALTER TABLE `settings` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `skills`
--

DROP TABLE IF EXISTS `skills`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `skills` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `name` varchar(150) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  PRIMARY KEY (`identifier`),
  UNIQUE KEY `name` (`name`)
) ENGINE=InnoDB AUTO_INCREMENT=3 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `skills`
--

LOCK TABLES `skills` WRITE;
/*!40000 ALTER TABLE `skills` DISABLE KEYS */;
INSERT INTO `skills` VALUES (1,'Русский C1 — свободный');
/*!40000 ALTER TABLE `skills` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `templates`
--

DROP TABLE IF EXISTS `templates`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `templates` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `user_identifier` int NOT NULL,
  `name` varchar(150) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `type` enum('invitation','rejection','recommendation','custom') CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `subject` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `content` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  KEY `user_identifier` (`user_identifier`),
  CONSTRAINT `templates_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `templates`
--

LOCK TABLES `templates` WRITE;
/*!40000 ALTER TABLE `templates` DISABLE KEYS */;
/*!40000 ALTER TABLE `templates` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `users`
--

DROP TABLE IF EXISTS `users`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `users` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `role_identifier` int NOT NULL,
  `full_name` varchar(150) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `login` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `email` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `password_hash` varchar(255) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `subscription_expires_at` datetime DEFAULT NULL,
  `is_active` tinyint(1) NOT NULL DEFAULT '1',
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  UNIQUE KEY `login` (`login`),
  UNIQUE KEY `email` (`email`),
  KEY `role_identifier` (`role_identifier`),
  CONSTRAINT `users_ibfk_1` FOREIGN KEY (`role_identifier`) REFERENCES `roles` (`identifier`)
) ENGINE=InnoDB AUTO_INCREMENT=2 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `users`
--

LOCK TABLES `users` WRITE;
/*!40000 ALTER TABLE `users` DISABLE KEYS */;
INSERT INTO `users` VALUES (1,1,'Денис','strudel',NULL,'pbkdf2-sha256$600000$F/D0eOzGSffG7rL/Vu6ziA==$bWz+HK1tYY5WMVltG5TfIExQT6i8vgxdewK5SVqt5f4=',NULL,1,'2026-12-02 16:46:44');
/*!40000 ALTER TABLE `users` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `vacancies`
--

DROP TABLE IF EXISTS `vacancies`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `vacancies` (
  `identifier` int NOT NULL AUTO_INCREMENT,
  `external_identifier` char(36) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `user_identifier` int NOT NULL,
  `title` varchar(300) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `company` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `location` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `salary_min` decimal(12,2) DEFAULT NULL,
  `salary_max` decimal(12,2) DEFAULT NULL,
  `currency` char(3) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `experience` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `salary_text` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `source_skill_data` json DEFAULT NULL,
  `employment_type` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `work_format` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `schedule` varchar(100) CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci DEFAULT NULL,
  `description` longtext CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL,
  `source_url` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  `status` enum('draft','active','closed','archived') CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'active',
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  `updated_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
  PRIMARY KEY (`identifier`),
  UNIQUE KEY `external_identifier` (`external_identifier`),
  KEY `idx_vacancy_status` (`user_identifier`,`status`),
  CONSTRAINT `vacancies_ibfk_1` FOREIGN KEY (`user_identifier`) REFERENCES `users` (`identifier`),
  CONSTRAINT `vacancies_chk_1` CHECK (((`salary_min` is null) or (`salary_min` >= 0))),
  CONSTRAINT `vacancies_chk_2` CHECK (((`salary_max` is null) or (`salary_max` >= 0))),
  CONSTRAINT `vacancies_chk_3` CHECK (((`salary_min` is null) or (`salary_max` is null) or (`salary_min` <= `salary_max`)))
) ENGINE=InnoDB AUTO_INCREMENT=6 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `vacancies`
--

LOCK TABLES `vacancies` WRITE;
/*!40000 ALTER TABLE `vacancies` DISABLE KEYS */;
INSERT INTO `vacancies` VALUES (1,'40e2ed75-a7d1-4fd3-8b33-c42209ef29d9',1,'ФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ','ФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ','Луганская Народная Республика, Город Брянка, Железняка улица, 6, Луганская Народная Республика',NULL,NULL,NULL,'Опыт работы не обязателен','85453–60453 RUB MONTH','[]',NULL,NULL,NULL,'Образование - среднее профессиональное, квалификация повар, повар-технолог. Рассматриваем прием на работу, в том числе участника СВО.\nОпыт работы не обязателен, но приветствуется.','https://trudvsem.ru/vacancy/card/1239400001334/fd7a2c78-3e0f-11f1-a0d4-9ff612ae1d3d','active','2026-12-02 17:01:34','2026-12-02 17:01:34'),(2,'ab692cbf-3d42-485f-ad86-2f0daa091861',1,'ФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ','ФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ','Луганская Народная Республика, Город Брянка, Железняка улица, 6, Луганская Народная Республика',NULL,NULL,NULL,'Опыт работы не обязателен','76669–76669 RUB MONTH','[]',NULL,NULL,NULL,'Образование среднее профессиональное, квалификация связист, электрослесарь.\nОпыт работы не обязателен, но приветствуется. Умение работать в команде.','https://trudvsem.ru/vacancy/card/1239400001334/39ec1ad8-3d87-11f1-a4ee-1b38588a033b','active','2026-12-02 17:01:51','2026-12-02 17:01:51'),(3,'842d31f5-5b3c-4ac9-a2bb-6c9cf5721539',1,'ФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ','ФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ','Луганская Народная Республика, Город Брянка, Железняка улица, 6, Луганская Народная Республика',NULL,NULL,NULL,'Опыт работы не обязателен','70123–70123 RUB MONTH','[]',NULL,NULL,NULL,'Образование среднее профессиональное, квалификация связист, электрослесарь.\nОпыт работы не обязателен, но приветствуется. Умение работать в команде.','https://trudvsem.ru/vacancy/card/1239400001334/6042dcf0-3d87-11f1-bbf9-4109eff034eb','active','2026-12-02 17:02:04','2026-12-02 17:02:04'),(4,'6b772ce8-aa5a-4da8-bd63-76ff5f616fc0',1,'Водитель пожарной машины','','',NULL,NULL,NULL,'Опыт работы не обязателен','','[]',NULL,NULL,NULL,'Портал Работа в России\nКарточка вакансии\nВодитель пожарной машины\nПрофессия входит в Справочник востребованных профессий\nДолжностные обязанности\nОбеспечение содержания закреплённой пожарной техники в состоянии постоянной боевой готовности. Проверка техники при смене караулов.\nТребования к кандидату\nКвалификация:\nНе требует квалификации.\nОбразование:\nОбщее образование\nТребования:\nОпыт работы не обязателен, водительское удостоверение на управление транспортным средством категории \"С\". Образование среднее общее.\nДанные по вакансии\nПрофессия:\nВодитель автомобиля\nТиповая профессия:\nВодитель автомобиля грузового/специального\nСфера деятельности:\nРаботы, не требующие квалификации\nГрафик работы:\nПолный рабочий день\nТип занятости:\nПолная занятость\nУсловия труда:\nОптимальные\nТип рабочего места:\nОбычное\nКоличество рабочих мест:\n2\nАдрес места работы:\nЛуганская Народная Республика, Город Брянка, Железняка улица, 6\nДанные вакансии проверены работодателем\nКонтактная информация\nКонтактное лицо:\nЗотик Елена Михайловна\nТелефон:\n+7(959) 104-06-47\nЭлектронная почта:\nIk.1@81.fsin.gov.ru\nВакансия на карте\nИнформация о регионе\nВыбранные объекты отображаются только на масштабе менее 2 км\n© Яндекс Условия использованияОткрыть в Яндекс КартахСоздать свою картуСлоиСхемаСпутникГибридПанорамы200 м\nЗаработная плата:\n67 970 руб.\nФЕДЕРАЛЬНОЕ КАЗЕННОЕ УЧРЕЖДЕНИЕ \"ИСПРАВИТЕЛЬНАЯ КОЛОНИЯ № 1 УПРАВЛЕНИЯ ФЕДЕРАЛЬНОЙ СЛУЖБЫ ИСПОЛНЕНИЯ НАКАЗАНИЙ ПО ЛУГАНСКОЙ НАРОДНОЙ РЕСПУБЛИКЕ\"\nЛуганская Народная Республика, Город Брянка, Железняка улица, 6\nПолная занятость\n№ 94-2026-2792937\nОбновлено: 11.11.2026\nСоздано: 21.04.2026\nСейчас просматривает 1 человек\nКоличество откликов\n1\nПросмотры вакансии\n9','https://trudvsem.ru/vacancy/card/1239400001334/547c60c8-3d88-11f1-bbf9-4109eff034eb','active','2026-12-02 17:02:30','2026-12-02 17:02:48'),(5,'2f707dbb-aa9e-49a0-bfe2-e3b9936e4897',1,'ГОСУДАРСТВЕННОЕ БЮДЖЕТНОЕ ПРОФЕССИОНАЛЬНОЕ ОБРАЗОВАТЕЛЬНОЕ УЧРЕЖДЕНИЕ ДОНЕЦКИЙ ПРОФЕССИОНАЛЬНО-ПЕДАГОГИЧЕСКИЙ КОЛЛЕДЖ','ГОСУДАРСТВЕННОЕ БЮДЖЕТНОЕ ПРОФЕССИОНАЛЬНОЕ ОБРАЗОВАТЕЛЬНОЕ УЧРЕЖДЕНИЕ ДОНЕЦКИЙ ПРОФЕССИОНАЛЬНО-ПЕДАГОГИЧЕСКИЙ КОЛЛЕДЖ','Донецкая Народная Республика, Город Донецк, Текстильщиков улица, дом: Д. 5;, Донецкая Народная Республика',NULL,NULL,NULL,'','27093–27093 RUB MONTH','[\"Русский C1 — свободный\"]',NULL,NULL,NULL,'Исполнительность, добросовестность, ответственность','https://trudvsem.ru/vacancy/card/1229300079755/de2817d1-c87e-11f1-999a-2f7506c6dfb2','active','2026-12-02 17:02:39','2026-12-02 17:02:38');
/*!40000 ALTER TABLE `vacancies` ENABLE KEYS */;
UNLOCK TABLES;

--
-- Table structure for table `vacancy_skills`
--

DROP TABLE IF EXISTS `vacancy_skills`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `vacancy_skills` (
  `vacancy_identifier` int NOT NULL,
  `skill_identifier` int NOT NULL,
  `requirement_type` enum('required','preferred','unspecified') CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci NOT NULL DEFAULT 'unspecified',
  `evidence` text CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci,
  PRIMARY KEY (`vacancy_identifier`,`skill_identifier`),
  KEY `skill_identifier` (`skill_identifier`),
  CONSTRAINT `vacancy_skills_ibfk_1` FOREIGN KEY (`vacancy_identifier`) REFERENCES `vacancies` (`identifier`) ON DELETE CASCADE,
  CONSTRAINT `vacancy_skills_ibfk_2` FOREIGN KEY (`skill_identifier`) REFERENCES `skills` (`identifier`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `vacancy_skills`
--

LOCK TABLES `vacancy_skills` WRITE;
/*!40000 ALTER TABLE `vacancy_skills` DISABLE KEYS */;
INSERT INTO `vacancy_skills` VALUES (5,1,'unspecified',NULL);
/*!40000 ALTER TABLE `vacancy_skills` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-02 20:07:39
