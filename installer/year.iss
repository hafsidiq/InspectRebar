; one Revit year: the add-in folder + its manifest (included three times by Inspect3D.iss)
Source: "{#PublishDir}\*.dll"; DestDir: "{userappdata}\Autodesk\Revit\Addins\{#Year}\Inspect3D"; Tasks: r{#Year}; Flags: ignoreversion
Source: "{#PublishDir}\*.json"; DestDir: "{userappdata}\Autodesk\Revit\Addins\{#Year}\Inspect3D"; Tasks: r{#Year}; Flags: ignoreversion skipifsourcedoesntexist
Source: "{#PublishDir}\Inspect3D.addin"; DestDir: "{userappdata}\Autodesk\Revit\Addins\{#Year}"; Tasks: r{#Year}; Flags: ignoreversion
