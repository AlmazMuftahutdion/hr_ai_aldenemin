-- HR AI 3.0 Commercial: MySQL 8.0.16+ (InnoDB).
-- Creates an independent database, never overwrites the original hr_ai.
-- Execute as a database administrator.
CREATE DATABASE IF NOT EXISTS hr_ai_commercial CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE hr_ai_commercial;

CREATE TABLE IF NOT EXISTS roles (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(50) NOT NULL UNIQUE,
    description VARCHAR(255),
    CHECK (name='user')
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS users (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    role_identifier INT NOT NULL,
    full_name VARCHAR(150) NOT NULL,
    login VARCHAR(100) NOT NULL UNIQUE,
    email VARCHAR(255) UNIQUE,
    password_hash VARCHAR(255) NOT NULL,
    subscription_expires_at DATETIME NULL,
    is_active BOOLEAN NOT NULL DEFAULT TRUE,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (role_identifier) REFERENCES roles(identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS vacancies (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    external_identifier CHAR(36) NOT NULL UNIQUE,
    user_identifier INT NOT NULL,
    title VARCHAR(300) NOT NULL,
    company TEXT,
    location TEXT,
    salary_min DECIMAL(12,2),
    salary_max DECIMAL(12,2),
    currency CHAR(3),
    experience TEXT,
    salary_text TEXT,
    source_skill_data JSON,
    employment_type VARCHAR(100),
    work_format VARCHAR(100),
    schedule VARCHAR(100),
    description LONGTEXT NOT NULL,
    source_url TEXT,
    status ENUM('draft','active','closed','archived') NOT NULL DEFAULT 'active',
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier),
    CHECK (salary_min IS NULL OR salary_min >= 0),
    CHECK (salary_max IS NULL OR salary_max >= 0),
    CHECK (salary_min IS NULL OR salary_max IS NULL OR salary_min <= salary_max),
    INDEX idx_vacancy_status (user_identifier, status)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS reports (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    vacancy_identifier INT NOT NULL,
    model_name VARCHAR(100) NOT NULL,
    model_version VARCHAR(50),
    summary TEXT,
    report_data JSON NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (vacancy_identifier) REFERENCES vacancies(identifier) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS candidates (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    external_identifier CHAR(36) NOT NULL UNIQUE,
    recruiter_note TEXT,
    user_identifier INT NOT NULL,
    full_name VARCHAR(300),
    email VARCHAR(255),
    phone VARCHAR(50),
    location VARCHAR(255),
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS resumes (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    candidate_identifier INT NOT NULL,
    position VARCHAR(255),
    experience TEXT,
    education TEXT,
    resume_text LONGTEXT NOT NULL,
    facts TEXT,
    source_url TEXT,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (candidate_identifier) REFERENCES candidates(identifier) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS applications (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    vacancy_identifier INT NOT NULL,
    candidate_identifier INT NOT NULL,
    status ENUM('new','review','interview','offer','hired','rejected') NOT NULL DEFAULT 'new',
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    FOREIGN KEY (vacancy_identifier) REFERENCES vacancies(identifier) ON DELETE CASCADE,
    FOREIGN KEY (candidate_identifier) REFERENCES candidates(identifier) ON DELETE CASCADE,
    UNIQUE KEY uq_application (vacancy_identifier, candidate_identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS skills (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    name VARCHAR(150) NOT NULL UNIQUE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS vacancy_skills (
    vacancy_identifier INT NOT NULL,
    skill_identifier INT NOT NULL,
    requirement_type ENUM('required','preferred','unspecified') NOT NULL DEFAULT 'unspecified',
    evidence TEXT,
    PRIMARY KEY (vacancy_identifier, skill_identifier),
    FOREIGN KEY (vacancy_identifier) REFERENCES vacancies(identifier) ON DELETE CASCADE,
    FOREIGN KEY (skill_identifier) REFERENCES skills(identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS candidate_skills (
    candidate_identifier INT NOT NULL,
    skill_identifier INT NOT NULL,
    evidence TEXT,
    PRIMARY KEY (candidate_identifier, skill_identifier),
    FOREIGN KEY (candidate_identifier) REFERENCES candidates(identifier) ON DELETE CASCADE,
    FOREIGN KEY (skill_identifier) REFERENCES skills(identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS notes (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    user_identifier INT NOT NULL,
    vacancy_identifier INT,
    application_identifier INT,
    content TEXT NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier),
    FOREIGN KEY (vacancy_identifier) REFERENCES vacancies(identifier),
    FOREIGN KEY (application_identifier) REFERENCES applications(identifier),
    CHECK ((vacancy_identifier IS NOT NULL AND application_identifier IS NULL) OR
           (vacancy_identifier IS NULL AND application_identifier IS NOT NULL))
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS templates (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    user_identifier INT NOT NULL,
    name VARCHAR(150) NOT NULL,
    type ENUM('invitation','rejection','recommendation','custom') NOT NULL,
    subject VARCHAR(255),
    content TEXT NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS letters (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    candidate_identifier INT,
    application_identifier INT,
    template_identifier INT,
    user_identifier INT NOT NULL,
    subject VARCHAR(255),
    content LONGTEXT NOT NULL,
    status ENUM('draft','approved','sent') NOT NULL DEFAULT 'draft',
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (application_identifier) REFERENCES applications(identifier) ON DELETE CASCADE,
    FOREIGN KEY (candidate_identifier) REFERENCES candidates(identifier) ON DELETE CASCADE,
    FOREIGN KEY (template_identifier) REFERENCES templates(identifier) ON DELETE SET NULL,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier)
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS settings (
    user_identifier INT NOT NULL,
    name VARCHAR(100) NOT NULL,
    `value` TEXT,
    PRIMARY KEY (user_identifier, name),
    FOREIGN KEY (user_identifier) REFERENCES users(identifier) ON DELETE CASCADE
) ENGINE=InnoDB;

INSERT IGNORE INTO roles (name, description) VALUES ('user', 'Standard user');
CREATE TABLE IF NOT EXISTS sessions (
    token_hash CHAR(64) PRIMARY KEY,
    user_identifier INT NOT NULL,
    expires_at DATETIME NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier) ON DELETE CASCADE,
    INDEX session_expiry (expires_at)
) ENGINE=InnoDB;
CREATE TABLE IF NOT EXISTS payments (
    payment_key CHAR(36) PRIMARY KEY,
    user_identifier INT NOT NULL,
    provider_payment_identifier VARCHAR(100) UNIQUE,
    amount DECIMAL(10,2) NOT NULL DEFAULT 99.00,
    currency CHAR(3) NOT NULL DEFAULT 'RUB',
    status ENUM('pending','succeeded','canceled') NOT NULL DEFAULT 'pending',
    confirmation_url TEXT,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    paid_at DATETIME NULL,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier),
    INDEX payment_owner (user_identifier, status)
) ENGINE=InnoDB;
