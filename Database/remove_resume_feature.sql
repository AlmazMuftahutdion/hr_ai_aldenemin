-- Remove the obsolete resume/candidate workflow from an existing HR AI database.
-- BACK UP hr_ai_commercial before running this migration.
-- Vacancy notes are preserved; notes linked only to applications are discarded.
USE hr_ai_commercial;

SET FOREIGN_KEY_CHECKS = 0;

DROP TABLE IF EXISTS letters;
DROP TABLE IF EXISTS templates;
DROP TABLE IF EXISTS candidate_skills;
DROP TABLE IF EXISTS applications;
DROP TABLE IF EXISTS resumes;
DROP TABLE IF EXISTS candidates;

DROP TABLE IF EXISTS notes_new;
CREATE TABLE notes_new (
    identifier INT AUTO_INCREMENT PRIMARY KEY,
    user_identifier INT NOT NULL,
    vacancy_identifier INT NOT NULL,
    content TEXT NOT NULL,
    created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP ON UPDATE CURRENT_TIMESTAMP,
    FOREIGN KEY (user_identifier) REFERENCES users(identifier) ON DELETE CASCADE,
    FOREIGN KEY (vacancy_identifier) REFERENCES vacancies(identifier) ON DELETE CASCADE,
    UNIQUE KEY uq_vacancy_note (vacancy_identifier)
) ENGINE = InnoDB;

INSERT INTO notes_new (identifier, user_identifier, vacancy_identifier, content, created_at, updated_at)
SELECT old_note.identifier, old_note.user_identifier, old_note.vacancy_identifier,
       old_note.content, old_note.created_at, old_note.updated_at
FROM notes AS old_note
INNER JOIN (
    SELECT vacancy_identifier, MAX(identifier) AS latest_identifier
    FROM notes
    WHERE vacancy_identifier IS NOT NULL
    GROUP BY vacancy_identifier
) AS latest_note ON latest_note.latest_identifier = old_note.identifier;

DROP TABLE notes;
RENAME TABLE notes_new TO notes;

SET FOREIGN_KEY_CHECKS = 1;
