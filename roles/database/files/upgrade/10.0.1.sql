-- defaults of label settings that 10.0.0 left to the code (issue #4944): store them like the other label settings
-- labels as source and destination of connections (off by default); Hasura only lets modellers assign labels while it is 'true'
INSERT INTO config (config_key, config_value, config_user) VALUES ('labelBasedModelling', 'false', 0) ON CONFLICT DO NOTHING;
-- how rule-based reports show the labels of rules
INSERT INTO config (config_key, config_value, config_user) VALUES ('ruleLabelDisplayMode', 'LabelColumns', 0) ON CONFLICT DO NOTHING;
INSERT INTO config (config_key, config_value, config_user) VALUES ('showRuleLevelLabels', 'true', 0) ON CONFLICT DO NOTHING;
