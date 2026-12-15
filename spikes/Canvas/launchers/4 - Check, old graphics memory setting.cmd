@echo off
rem A check, not a target: same as Normal but with the graphics-memory setting the first version used.
rem If this one stutters and Normal does not, that setting was the cause.
start "" "%~dp0HammockCanvasBenchmark.exe" --gpu-cache-mb 0 --label "normal, old graphics memory setting"
