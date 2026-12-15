// Included in [Code] for public setup only. ToolPins.iss is generated from
// the reviewed executables list in Source/Windows/Components.txt.
#include "ToolPins.iss"

var
  Downloads: TDownloadWizardPage;

procedure InitializeWizard;
begin
  Downloads := CreateDownloadPage('Getting your media tools',
    'Setup checks every download before installing RipStream.', nil);
  Downloads.ShowBaseNameInsteadOfUrl := True;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo,
  MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := 'Choose Install to get these tools directly from GitHub:' + NewLine +
    Space + 'FFmpeg and FFprobe 9.1 from Gyan' + NewLine +
    Space + 'yt-dlp 2026.12.12 and Deno 2.9.9 from their developers' + NewLine +
    'Up to 188 MB. Setup verifies all files and reuses matching tools.' +
    NewLine + NewLine + MemoDirInfo;
  if MemoTasksInfo <> '' then
    Result := Result + NewLine + NewLine + MemoTasksInfo;
end;

function ReuseTool(const Target, Name, Digest: String): Boolean;
var
  Path: String;
begin
  Path := Target + '\tools\' + Name;
  Result := FileExists(Path) and (CompareText(GetSHA256OfFile(Path), Digest) = 0);
end;

function StageMediaTools(const Target: String): String;
var
  Tools, Temp, Problem: String;
  Code: Integer;
begin
  Result := '';
  Tools := Target + '\tools\';
  Temp := ExpandConstant('{tmp}\');
  try
    if ReuseTool(Target, 'deno.exe', '{#DenoHash}') and
       ReuseTool(Target, 'yt-dlp.exe', '{#YtHash}') and
       ReuseTool(Target, 'ffmpeg.exe', '{#FFmpegHash}') and
       ReuseTool(Target, 'ffprobe.exe', '{#FFprobeHash}') then
    begin
      Log('Reusing all four verified media tools.');
      if not (CopyFile(Tools + 'deno.exe', Temp + 'deno.exe', False) and
          CopyFile(Tools + 'ffmpeg.exe', Temp + 'ffmpeg.exe', False) and
          CopyFile(Tools + 'ffprobe.exe', Temp + 'ffprobe.exe', False) and
          CopyFile(Tools + 'yt-dlp.exe', Temp + 'yt-dlp.exe', False)) then
        RaiseException('Close open copies of RipStream and try again.');
    end else begin
      if WizardSilent and (ExpandConstant('{param:DOWNLOADTOOLS|0}') <> '1') then
      begin
        Result := 'Run Setup interactively to confirm the media tool downloads.';
        Exit;
      end;
      Downloads.Clear;
      Downloads.Add('https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp.exe',
        'yt-dlp.exe', '{#YtHash}');
      Downloads.Add('https://github.com/denoland/deno/releases/download/v2.9.9/deno-x86_64-pc-windows-msvc.zip',
        'Deno.zip', 'efdeb5d780faba02b4af2dddaaae6b360c188f97f0e43774df56e0240b7aeade');
      Downloads.Add('https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip',
        'FFmpeg.zip', 'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd');
      Downloads.Show;
      try
        Downloads.Download;
        Downloads.SetText('Checking the media tools...', 'This can take a moment.');
        ExtractTemporaryFile('UnpackTools.exe');
        if not Exec(Temp + 'UnpackTools.exe', '', Temp, SW_HIDE, ewWaitUntilTerminated, Code) or
           (Code <> 0) then
          RaiseException('Could not unpack the verified downloads. Check free space and try again.');
      finally
        Downloads.Hide;
      end;
    end;
    { Refuse invalid files before installation starts. The external [Files]
      entries independently verify the bytes again during installation. }
    if (CompareText(GetSHA256OfFile(Temp + 'deno.exe'), '{#DenoHash}') <> 0) or
       (CompareText(GetSHA256OfFile(Temp + 'ffmpeg.exe'), '{#FFmpegHash}') <> 0) or
       (CompareText(GetSHA256OfFile(Temp + 'ffprobe.exe'), '{#FFprobeHash}') <> 0) or
       (CompareText(GetSHA256OfFile(Temp + 'yt-dlp.exe'), '{#YtHash}') <> 0) then
      RaiseException('A media tool failed its SHA-256 check. Installation stopped.');
    Log('Verified the SHA-256 of all four media tools.');
  except
    Problem := GetExceptionMessage;
    if Downloads.AbortedByUser then
      Result := 'Download cancelled. You can run Setup again later.'
    else
      Result := 'Setup could not prepare the media tools. Check your connection to GitHub and try again.' + #13#10 + Problem;
    Log(Result);
  end;
end;
